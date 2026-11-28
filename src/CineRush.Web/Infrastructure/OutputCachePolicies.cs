using Microsoft.AspNetCore.OutputCaching;

namespace CineRush.Web.Infrastructure;

public static class OutputCachePolicyNames
{
    public const string MoviesCatalog = "MoviesCatalog";
    public const string MovieDetail = "MovieDetail";
}

/// <summary>
/// Output cache policy that caches anonymous 200 GET responses while allowing explicit bypass via
/// 'X-Cache-Bypass: true' or '?bypassCache=true' for repeatable before/after benchmarking.
/// </summary>
public sealed class BypassableOutputCachePolicy : IOutputCachePolicy
{
    private readonly TimeSpan _duration;
    private readonly string _tag;

    public BypassableOutputCachePolicy(TimeSpan duration, string tag)
    {
        _duration = duration;
        _tag = tag;
    }

    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        var req = context.HttpContext.Request;
        var bypass =
            string.Equals(req.Headers["X-Cache-Bypass"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(req.Query["bypassCache"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);

        var isCacheableMethod = HttpMethods.IsGet(req.Method) || HttpMethods.IsHead(req.Method);
        if (bypass || !isCacheableMethod)
        {
            context.EnableOutputCaching = false;
            context.AllowCacheLookup = false;
            context.AllowCacheStorage = false;
            return ValueTask.CompletedTask;
        }

        context.EnableOutputCaching = true;
        context.AllowCacheLookup = true;
        context.AllowCacheStorage = true;
        context.AllowLocking = true;
        context.ResponseExpirationTimeSpan = _duration;
        context.Tags.Add(_tag);
        context.CacheVaryByRules.QueryKeys = "*";
        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        if (!context.HttpContext.Response.HasStarted)
        {
            context.HttpContext.Response.Headers["X-Output-Cache"] = "HIT";
        }
        return ValueTask.CompletedTask;
    }

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        var response = context.HttpContext.Response;
        if (response.StatusCode != StatusCodes.Status200OK)
        {
            context.AllowCacheStorage = false;
        }
        else if (!response.HasStarted)
        {
            response.Headers["X-Output-Cache"] = "MISS";
        }

        return ValueTask.CompletedTask;
    }
}
