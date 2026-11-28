using CineRush.Application.Bookings.Interfaces;

namespace CineRush.Infrastructure.Bookings;

/// <summary>
/// Fallback no-op notifier used only if Web host doesn't register SignalRSeatNotifier.
/// </summary>
public sealed class NullRealtimeSeatNotifier : IRealtimeSeatNotifier
{
    public Task NotifySeatsChangedAsync(
        Guid showtimeId,
        IReadOnlyCollection<SeatStateChangedEvent> changes,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task NotifyUserBookingAsync(
        Guid userId,
        BookingRealtimeNotification notification,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
