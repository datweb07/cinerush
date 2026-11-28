using CineRush.Application.Bookings.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace CineRush.Web.Hubs;

public sealed class SignalRSeatNotifier : IRealtimeSeatNotifier
{
    private readonly IHubContext<SeatHub> _seatHub;
    private readonly IHubContext<NotificationHub> _notificationHub;

    public SignalRSeatNotifier(
        IHubContext<SeatHub> seatHub,
        IHubContext<NotificationHub> notificationHub)
    {
        _seatHub = seatHub;
        _notificationHub = notificationHub;
    }

    public Task NotifySeatsChangedAsync(
        Guid showtimeId,
        IReadOnlyCollection<SeatStateChangedEvent> changes,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            showtimeId,
            sentAtUtc = DateTimeOffset.UtcNow,
            changes = changes.Select(c => new
            {
                showtimeSeatId = c.ShowtimeSeatId,
                status = c.Status.ToString(),
                heldByUserId = c.HeldByUserId,
                holdExpiresAt = c.HoldExpiresAt,
                reason = c.Reason
            })
        };

        return _seatHub.Clients
            .Group(SeatHub.GroupName(showtimeId))
            .SendAsync("SeatsUpdated", payload, cancellationToken);
    }

    public Task NotifyUserBookingAsync(
        Guid userId,
        BookingRealtimeNotification notification,
        CancellationToken cancellationToken = default)
    {
        return _notificationHub.Clients
            .Group(NotificationHub.UserGroupName(userId))
            .SendAsync("BookingNotification", notification, cancellationToken);
    }
}
