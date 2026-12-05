using Asp.Versioning;
using CineRush.Application.Admin;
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
    private readonly IQueueMetricsTracker _queueMetrics;
    private readonly IDlqManagementService _dlqService;

    public SystemApiController(
        ICacheService cache,
        ISignalRConnectionTracker signalR,
        IQueueMetricsTracker queueMetrics,
        IDlqManagementService dlqService)
    {
        _cache = cache;
        _signalR = signalR;
        _queueMetrics = queueMetrics;
        _dlqService = dlqService;
    }

    /// <summary>
    /// Internal runtime metrics snapshot (cache hit rate, RabbitMQ queue/DLQ depth, active SignalR connections).
    /// </summary>
    [HttpGet("metrics-summary")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetMetricsSummary()
    {
        return Ok(new
        {
            timestampUtc = DateTimeOffset.UtcNow,
            cache = _cache.GetStats(),
            queue = _queueMetrics.GetSnapshot(),
            signalR = new
            {
                seatHubConnections = _signalR.ActiveSeatHubConnections,
                notificationHubConnections = _signalR.ActiveNotificationHubConnections,
                totalActiveConnections = _signalR.TotalActiveConnections
            }
        });
    }

    [HttpGet("dlq")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    [ProducesResponseType(typeof(DlqSnapshotDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DlqSnapshotDto>> PeekDlq([FromQuery] int maxCount = 20, CancellationToken ct = default)
        => Ok(await _dlqService.PeekDlqAsync(maxCount, ct));

    [HttpPost("dlq/replay")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    [ProducesResponseType(typeof(DlqReplayResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DlqReplayResultDto>> ReplayDlq([FromQuery] int maxCount = 20, CancellationToken ct = default)
        => Ok(await _dlqService.ReplayDlqAsync(maxCount, ct));
}
