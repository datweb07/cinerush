using CineRush.Domain.Enums;

namespace CineRush.Application.Bookings.Interfaces;

public sealed record SeatStateChangedEvent(
    Guid ShowtimeSeatId,
    ShowtimeSeatStatus Status,
    Guid? HeldByUserId,
    DateTimeOffset? HoldExpiresAt,
    string Reason);

public sealed record BookingRealtimeNotification(
    Guid BookingId,
    string BookingCode,
    string Type,
    string Message,
    DateTimeOffset TimestampUtc);

/// <summary>
/// Port for broadcasting realtime seat map and user booking events (implemented via SignalR in Web).
/// </summary>
public interface IRealtimeSeatNotifier
{
    Task NotifySeatsChangedAsync(
        Guid showtimeId,
        IReadOnlyCollection<SeatStateChangedEvent> changes,
        CancellationToken cancellationToken = default);

    Task NotifyUserBookingAsync(
        Guid userId,
        BookingRealtimeNotification notification,
        CancellationToken cancellationToken = default);
}

public interface ISignalRConnectionTracker
{
    int ActiveSeatHubConnections { get; }
    int ActiveNotificationHubConnections { get; }
    int TotalActiveConnections { get; }
    void SeatHubConnected();
    void SeatHubDisconnected();
    void NotificationHubConnected();
    void NotificationHubDisconnected();
}

public sealed record SweepResult(
    int ReleasedSeatCount,
    int ExpiredBookingCount,
    int CleanedIdempotencyCount);

public interface ISeatHoldSweeper
{
    Task<SweepResult> SweepExpiredHoldsAsync(CancellationToken cancellationToken = default);
}
