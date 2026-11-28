using CineRush.Application.Bookings.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CineRush.Web.Hubs;

[AllowAnonymous]
public sealed class SeatHub : Hub
{
    private readonly ISignalRConnectionTracker _tracker;
    private readonly ILogger<SeatHub> _logger;

    public SeatHub(ISignalRConnectionTracker tracker, ILogger<SeatHub> logger)
    {
        _tracker = tracker;
        _logger = logger;
    }

    public static string GroupName(Guid showtimeId) => $"showtime:{showtimeId:N}";

    public override Task OnConnectedAsync()
    {
        _tracker.SeatHubConnected();
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _tracker.SeatHubDisconnected();
        return base.OnDisconnectedAsync(exception);
    }

    public async Task JoinShowtime(Guid showtimeId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(showtimeId));
        _logger.LogDebug("Connection {ConnectionId} joined showtime group {ShowtimeId}", Context.ConnectionId, showtimeId);
    }

    public async Task LeaveShowtime(Guid showtimeId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(showtimeId));
    }
}
