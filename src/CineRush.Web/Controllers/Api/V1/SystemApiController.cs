using Asp.Versioning;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/system")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
public sealed class SystemApiController : ControllerBase
{
    private readonly ICacheService _cache;
    private readonly ISignalRConnectionTracker _signalR;

    public SystemApiController(ICacheService cache, ISignalRConnectionTracker signalR)
    {
        _cache = cache;
        _signalR = signalR;
    }

    /// <summary>
    /// Internal runtime metrics snapshot (cache hit rate, stampede coalescing, active SignalR connections).
    /// </summary>
    [HttpGet("metrics-summary")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetMetricsSummary()
    {
        var cacheStats = _cache.GetStats();
        return Ok(new
        {
            timestampUtc = DateTimeOffset.UtcNow,
            cache = cacheStats,
            signalR = new
            {
                seatHubConnections = _signalR.ActiveSeatHubConnections,
                notificationHubConnections = _signalR.ActiveNotificationHubConnections,
                totalActiveConnections = _signalR.TotalActiveConnections
            }
        });
    }
}
