using CineRush.Application.Bookings.Interfaces;

namespace CineRush.Web.Hubs;

public sealed class SignalRConnectionTracker : ISignalRConnectionTracker
{
    private int _seatHubConnections;
    private int _notificationHubConnections;

    public int ActiveSeatHubConnections => Volatile.Read(ref _seatHubConnections);
    public int ActiveNotificationHubConnections => Volatile.Read(ref _notificationHubConnections);
    public int TotalActiveConnections => ActiveSeatHubConnections + ActiveNotificationHubConnections;

    public void SeatHubConnected() => Interlocked.Increment(ref _seatHubConnections);
    public void SeatHubDisconnected() => Interlocked.Decrement(ref _seatHubConnections);
    public void NotificationHubConnected() => Interlocked.Increment(ref _notificationHubConnections);
    public void NotificationHubDisconnected() => Interlocked.Decrement(ref _notificationHubConnections);
}
