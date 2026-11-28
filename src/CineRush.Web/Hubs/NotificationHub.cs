using System.Security.Claims;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CineRush.Web.Hubs;

[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
public sealed class NotificationHub : Hub
{
    private readonly ISignalRConnectionTracker _tracker;

    public NotificationHub(ISignalRConnectionTracker tracker)
    {
        _tracker = tracker;
    }

    public static string UserGroupName(Guid userId) => $"user:{userId:N}";

    public override async Task OnConnectedAsync()
    {
        _tracker.NotificationHubConnected();

        var userIdRaw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? Context.User?.FindFirstValue("sub");

        if (Guid.TryParse(userIdRaw, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroupName(userId));
        }

        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _tracker.NotificationHubDisconnected();
        return base.OnDisconnectedAsync(exception);
    }
}
