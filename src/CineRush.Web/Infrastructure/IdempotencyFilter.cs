using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CineRush.Web.Infrastructure;

[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotentAttribute : Attribute, IFilterFactory
{
    public bool Required { get; set; } = true;
    public int TtlHours { get; set; } = 24;
    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider)
    {
        return new IdempotencyActionFilter(
            serviceProvider.GetRequiredService<CineRushDbContext>(),
            serviceProvider.GetRequiredService<IDateTimeProvider>(),
            serviceProvider.GetRequiredService<ICurrentUserService>(),
            serviceProvider.GetRequiredService<ILogger<IdempotencyActionFilter>>(),
            Required,
            TtlHours);
    }
}

public sealed class IdempotencyActionFilter : IAsyncActionFilter
{
    public const string HeaderName = "Idempotency-Key";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<IdempotencyActionFilter> _logger;
    private readonly bool _required;
    private readonly int _ttlHours;

    public IdempotencyActionFilter(
        CineRushDbContext db,
        IDateTimeProvider clock,
        ICurrentUserService currentUser,
        ILogger<IdempotencyActionFilter> logger,
        bool required,
        int ttlHours)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _logger = logger;
        _required = required;
        _ttlHours = ttlHours;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var rawKey = httpContext.Request.Headers[HeaderName].FirstOrDefault()?.Trim();

        if (string.IsNullOrWhiteSpace(rawKey))
        {
            if (!_required)
            {
                await next();
                return;
            }

            context.Result = BuildProblemResult(
                httpContext,
                StatusCodes.Status400BadRequest,
                "Missing Idempotency-Key",
                $"Header '{HeaderName}' is required for this operation.",
                "IDEMPOTENCY_KEY_REQUIRED");
            return;
        }

        if (rawKey.Length > 90)
        {
            context.Result = BuildProblemResult(
                httpContext,
                StatusCodes.Status400BadRequest,
                "Invalid Idempotency-Key",
                $"Header '{HeaderName}' must not exceed 90 characters.",
                "IDEMPOTENCY_KEY_INVALID");
            return;
        }

        var userId = _currentUser.UserId;
        var scopedKey = $"{(userId?.ToString("N") ?? "anon")}:{rawKey}";
        var requestHash = ComputeRequestHash(httpContext, userId, context.ActionArguments);
        var now = _clock.UtcNow;
        var ct = httpContext.RequestAborted;

        var existing = await _db.IdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Key == scopedKey, ct);

        if (existing is not null && existing.ExpiresAt > now)
        {
            context.Result = HandleExistingRecord(httpContext, existing, requestHash);
            return;
        }

        if (existing is not null && existing.ExpiresAt <= now)
        {
            await _db.IdempotencyRecords.Where(r => r.Key == scopedKey).ExecuteDeleteAsync(ct);
        }

        var sentinel = new IdempotencyRecord(
            scopedKey,
            userId,
            requestHash,
            responseStatus: 0,
            responseBody: string.Empty,
            createdAt: now,
            expiresAt: now.AddHours(_ttlHours));

        _db.IdempotencyRecords.Add(sentinel);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _db.Entry(sentinel).State = EntityState.Detached;

            // Brief backoff in case the winning concurrent request is finishing right now
            await Task.Delay(120, ct);
            var winner = await _db.IdempotencyRecords
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Key == scopedKey, ct);

            if (winner is not null)
            {
                context.Result = HandleExistingRecord(httpContext, winner, requestHash);
                return;
            }

            context.Result = BuildProblemResult(
                httpContext,
                StatusCodes.Status409Conflict,
                "Request In Progress",
                "A request with this Idempotency-Key is currently being processed. Please retry shortly.",
                "IDEMPOTENCY_IN_PROGRESS");
            return;
        }

        ActionExecutedContext executed;
        try
        {
            executed = await next();
        }
        catch
        {
            await DeleteSentinelSafeAsync(scopedKey);
            throw;
        }

        if (executed.Exception is not null && !executed.ExceptionHandled)
        {
            await DeleteSentinelSafeAsync(scopedKey);
            return;
        }

        if (executed.Result is ObjectResult objectResult)
        {
            var statusCode = objectResult.StatusCode ?? StatusCodes.Status200OK;
            if (statusCode is >= 200 and < 300)
            {
                var body = JsonSerializer.Serialize(objectResult.Value, JsonOptions);
                var tracked = await _db.IdempotencyRecords.FirstOrDefaultAsync(r => r.Key == scopedKey, ct);
                if (tracked is not null)
                {
                    tracked.Complete(statusCode, body);
                    await _db.SaveChangesAsync(ct);
                }
                httpContext.Response.Headers["X-Idempotency-Replayed"] = "false";
                return;
            }
        }
        else if (executed.Result is StatusCodeResult statusResult && statusResult.StatusCode is >= 200 and < 300)
        {
            var tracked = await _db.IdempotencyRecords.FirstOrDefaultAsync(r => r.Key == scopedKey, ct);
            if (tracked is not null)
            {
                tracked.Complete(statusResult.StatusCode, string.Empty);
                await _db.SaveChangesAsync(ct);
            }
            httpContext.Response.Headers["X-Idempotency-Replayed"] = "false";
            return;
        }

        // Non-2xx results are not locked permanently so clients can fix input and retry
        await DeleteSentinelSafeAsync(scopedKey);
    }

    private IActionResult HandleExistingRecord(HttpContext httpContext, IdempotencyRecord existing, string requestHash)
    {
        if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return BuildProblemResult(
                httpContext,
                StatusCodes.Status422UnprocessableEntity,
                "Idempotency Key Payload Mismatch",
                "This Idempotency-Key was already used with a different request payload.",
                "IDEMPOTENCY_PAYLOAD_MISMATCH");
        }

        if (existing.ResponseStatus == 0)
        {
            return BuildProblemResult(
                httpContext,
                StatusCodes.Status409Conflict,
                "Request In Progress",
                "A request with this Idempotency-Key is currently being processed. Please retry shortly.",
                "IDEMPOTENCY_IN_PROGRESS");
        }

        _logger.LogInformation("Replaying cached idempotent response for key {Key} (Status={Status})", existing.Key, existing.ResponseStatus);
        httpContext.Response.Headers["X-Idempotency-Replayed"] = "true";

        return new ContentResult
        {
            StatusCode = existing.ResponseStatus,
            ContentType = "application/json",
            Content = existing.ResponseBody
        };
    }

    private async Task DeleteSentinelSafeAsync(string scopedKey)
    {
        try
        {
            await _db.IdempotencyRecords.Where(r => r.Key == scopedKey).ExecuteDeleteAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to clean up sentinel idempotency record {Key}", scopedKey);
        }
    }

    private static string ComputeRequestHash(HttpContext httpContext, Guid? userId, IDictionary<string, object?> actionArguments)
    {
        var argsJson = JsonSerializer.Serialize(
            actionArguments
                .Where(kv => kv.Value is not CancellationToken)
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .ToDictionary(kv => kv.Key, kv => kv.Value),
            JsonOptions);

        var canonical = $"{httpContext.Request.Method}|{httpContext.Request.Path.Value?.ToLowerInvariant()}|{userId}|{argsJson}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static ObjectResult BuildProblemResult(
        HttpContext httpContext,
        int statusCode,
        string title,
        string detail,
        string errorCode)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        return new ObjectResult(problem)
        {
            StatusCode = statusCode,
            ContentTypes = { "application/problem+json" }
        };
    }
}
