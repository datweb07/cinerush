using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class Notification : BaseEntity
{
    public Guid UserId { get; private set; }
    public string Type { get; private set; } = "System";
    public string Title { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public string? LinkUrl { get; private set; }
    public bool IsRead { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }

    private Notification() { }

    public Notification(Guid userId, string type, string title, string message, string? linkUrl = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("NOTIFICATION_TITLE_REQUIRED", "Notification title is required.");
        if (string.IsNullOrWhiteSpace(message))
            throw new DomainException("NOTIFICATION_MESSAGE_REQUIRED", "Notification message is required.");

        UserId = userId;
        Type = string.IsNullOrWhiteSpace(type) ? "System" : type.Trim();
        Title = title.Trim();
        Message = message.Trim();
        LinkUrl = string.IsNullOrWhiteSpace(linkUrl) ? null : linkUrl.Trim();
        IsRead = false;
    }

    public void MarkRead(DateTimeOffset utcNow)
    {
        if (IsRead)
            return;

        IsRead = true;
        ReadAt = utcNow;
        Touch(utcNow);
    }
}
