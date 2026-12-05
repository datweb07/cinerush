using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class Banner : BaseEntity
{
    public string Title { get; private set; } = string.Empty;
    public string? Subtitle { get; private set; }
    public string ImageUrl { get; private set; } = string.Empty;
    public string? LinkUrl { get; private set; }
    public string Placement { get; private set; } = "Hero";
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset? StartsAt { get; private set; }
    public DateTimeOffset? EndsAt { get; private set; }

    private Banner() { }

    public Banner(
        string title,
        string? subtitle,
        string imageUrl,
        string? linkUrl = null,
        string placement = "Hero",
        int sortOrder = 0,
        bool isActive = true,
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("BANNER_TITLE_REQUIRED", "Tiêu đề banner không được để trống.");
        if (string.IsNullOrWhiteSpace(imageUrl))
            throw new DomainException("BANNER_IMAGE_REQUIRED", "URL ảnh banner không được để trống.");

        Title = title.Trim();
        Subtitle = string.IsNullOrWhiteSpace(subtitle) ? null : subtitle.Trim();
        ImageUrl = imageUrl.Trim();
        LinkUrl = string.IsNullOrWhiteSpace(linkUrl) ? null : linkUrl.Trim();
        Placement = string.IsNullOrWhiteSpace(placement) ? "Hero" : placement.Trim();
        SortOrder = sortOrder;
        IsActive = isActive;
        StartsAt = startsAt;
        EndsAt = endsAt;
    }

    public void SetActive(bool active, DateTimeOffset utcNow)
    {
        IsActive = active;
        Touch(utcNow);
    }
}
