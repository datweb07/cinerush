using CineRush.Domain.Common;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Infrastructure;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger,
        IHostEnvironment environment)
    {
        _logger = logger;
        _environment = environment;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // ExceptionHandlerMiddleware rewrites Request.Path to "/Home/Error" before calling IExceptionHandler;
        // always inspect IExceptionHandlerPathFeature for the original request path.
        var originalPath = httpContext.Features.Get<IExceptionHandlerPathFeature>()?.Path
            ?? httpContext.Request.Path.Value
            ?? string.Empty;

        // Let MVC's HTML error page handle non-API browser navigation requests
        var isApiRequest =
            originalPath.StartsWith("/api", StringComparison.OrdinalIgnoreCase) ||
            httpContext.Request.Headers.Accept.Any(h =>
                h is not null && h.Contains("application/json", StringComparison.OrdinalIgnoreCase));

        if (!isApiRequest)
        {
            return false;
        }

        var traceId = httpContext.TraceIdentifier;

        if (exception is ValidationException validationException)
        {
            var errors = validationException.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

            var validationProblem = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation Failed",
                Detail = "One or more validation errors occurred.",
                Instance = originalPath
            };
            validationProblem.Extensions["errorCode"] = "VALIDATION_FAILED";
            validationProblem.Extensions["traceId"] = traceId;

            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            httpContext.Response.ContentType = "application/problem+json";
            await httpContext.Response.WriteAsJsonAsync(validationProblem, cancellationToken);
            return true;
        }

        var (statusCode, title, errorCode, detail) = exception switch
        {
            DomainException domainEx => MapDomainException(domainEx),
            UnauthorizedAccessException => (
                StatusCodes.Status401Unauthorized,
                "Unauthorized",
                "AUTH_UNAUTHORIZED",
                "Authentication is required."),
            _ => (
                StatusCodes.Status500InternalServerError,
                "Internal Server Error",
                "INTERNAL_SERVER_ERROR",
                _environment.IsDevelopment()
                    ? exception.Message
                    : "An unexpected error occurred. Please contact support with the traceId.")
        };

        if (statusCode >= 500)
        {
            _logger.LogError(exception, "Unhandled exception on {Method} {Path} (TraceId: {TraceId})",
                httpContext.Request.Method, httpContext.Request.Path, traceId);
        }
        else
        {
            _logger.LogWarning("Handled business error {ErrorCode} ({StatusCode}) on {Method} {Path}: {Message}",
                errorCode, statusCode, httpContext.Request.Method, httpContext.Request.Path, detail);
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = originalPath
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = traceId;

        httpContext.Response.StatusCode = statusCode;
        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }

    private static (int StatusCode, string Title, string ErrorCode, string Detail) MapDomainException(DomainException ex)
    {
        var code = ex.ErrorCode;

        if (code == "REDIS_UNAVAILABLE")
            return (StatusCodes.Status503ServiceUnavailable, "Service Unavailable", code, ex.Message);

        if (code == "PAYMENT_INVALID_SIGNATURE")
            return (StatusCodes.Status401Unauthorized, "Unauthorized", code, ex.Message);

        if (code.EndsWith("_NOT_FOUND", StringComparison.Ordinal))
            return (StatusCodes.Status404NotFound, "Not Found", code, ex.Message);

        if (code == "AUTH_ACCOUNT_LOCKED")
            return (StatusCodes.Status423Locked, "Account Locked", code, ex.Message);

        if (code == "AUTH_FORBIDDEN" || code == "SEAT_HELD_BY_ANOTHER_USER" || code.EndsWith("_FORBIDDEN", StringComparison.Ordinal))
            return (StatusCodes.Status403Forbidden, "Forbidden", code, ex.Message);

        if (code.StartsWith("AUTH_", StringComparison.Ordinal) && code != "AUTH_REGISTRATION_FAILED")
            return (StatusCodes.Status401Unauthorized, "Unauthorized", code, ex.Message);

        if (code.EndsWith("_ALREADY_EXISTS", StringComparison.Ordinal) ||
            code.EndsWith("_CONFLICT", StringComparison.Ordinal) ||
            code.StartsWith("SEAT_ALREADY_", StringComparison.Ordinal) ||
            code.StartsWith("TICKET_ALREADY_", StringComparison.Ordinal) ||
            code == "HOLD_ALREADY_EXTENDED")
        {
            return (StatusCodes.Status409Conflict, "Conflict", code, ex.Message);
        }

        return (StatusCodes.Status400BadRequest, "Bad Request", code, ex.Message);
    }
}
