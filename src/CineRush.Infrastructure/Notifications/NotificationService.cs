using CineRush.Application.Common.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Notifications;

public sealed class NotificationService : INotificationService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;

    public NotificationService(CineRushDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task CreateAsync(
        Guid userId,
        string type,
        string title,
        string message,
        string? linkUrl = null,
        CancellationToken cancellationToken = default)
    {
        var notification = new Notification(userId, type, title, message, linkUrl);
        _db.Notifications.Add(notification);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<NotificationListResponse> GetUserNotificationsAsync(
        Guid userId,
        int take = 20,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 100);

        var unreadCount = await _db.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == userId && !n.IsRead, cancellationToken);

        var items = await _db.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(take)
            .Select(n => new NotificationDto(
                n.Id,
                n.Type,
                n.Title,
                n.Message,
                n.LinkUrl,
                n.IsRead,
                n.CreatedAt))
            .ToListAsync(cancellationToken);

        return new NotificationListResponse(unreadCount, items);
    }

    public async Task MarkAsReadAsync(
        Guid notificationId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var notification = await _db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, cancellationToken);

        if (notification is null)
            return;

        notification.MarkRead(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkAllAsReadAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        await _db.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAt, now)
                .SetProperty(n => n.UpdatedAt, now),
                cancellationToken);
    }
}
