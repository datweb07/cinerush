namespace CineRush.Application.Notifications;

public sealed record NotificationDto(
    Guid Id,
    string Type,
    string Title,
    string Message,
    string? LinkUrl,
    bool IsRead,
    DateTimeOffset CreatedAt);

public sealed record NotificationListResponse(
    int UnreadCount,
    IReadOnlyCollection<NotificationDto> Items);

public interface INotificationService
{
    Task CreateAsync(
        Guid userId,
        string type,
        string title,
        string message,
        string? linkUrl = null,
        CancellationToken cancellationToken = default);

    Task<NotificationListResponse> GetUserNotificationsAsync(
        Guid userId,
        int take = 20,
        CancellationToken cancellationToken = default);

    Task MarkAsReadAsync(
        Guid notificationId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task MarkAllAsReadAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
