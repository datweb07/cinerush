using Asp.Versioning;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Domain.Constants;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/notifications")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
[EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
public sealed class NotificationsApiController : ControllerBase
{
    private readonly INotificationService _notificationService;
    private readonly ICurrentUserService _currentUser;

    public NotificationsApiController(INotificationService notificationService, ICurrentUserService currentUser)
    {
        _notificationService = notificationService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [ProducesResponseType(typeof(NotificationListResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<NotificationListResponse>> GetMyNotifications(
        [FromQuery] int take = 15,
        CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        return Ok(await _notificationService.GetUserNotificationsAsync(_currentUser.UserId.Value, take, cancellationToken));
    }

    [HttpPost("{notificationId:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkRead(Guid notificationId, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        await _notificationService.MarkAsReadAsync(notificationId, _currentUser.UserId.Value, cancellationToken);
        return NoContent();
    }

    [HttpPost("read-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        await _notificationService.MarkAllAsReadAsync(_currentUser.UserId.Value, cancellationToken);
        return NoContent();
    }
}
