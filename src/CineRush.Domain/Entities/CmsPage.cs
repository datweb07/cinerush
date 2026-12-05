using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class CmsPage : BaseEntity
{
    public string Slug { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public bool IsPublished { get; private set; } = true;

    private CmsPage() { }

    public CmsPage(string slug, string title, string content, bool isPublished = true)
    {
        if (string.IsNullOrWhiteSpace(slug))
            throw new DomainException("CMS_SLUG_REQUIRED", "Slug trang tĩnh không được để trống.");
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("CMS_TITLE_REQUIRED", "Tiêu đề trang tĩnh không được để trống.");

        Slug = slug.Trim().ToLowerInvariant();
        Title = title.Trim();
        Content = content?.Trim() ?? string.Empty;
        IsPublished = isPublished;
    }

    public void Update(string title, string content, bool isPublished, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("CMS_TITLE_REQUIRED", "Tiêu đề trang tĩnh không được để trống.");

        Title = title.Trim();
        Content = content?.Trim() ?? string.Empty;
        IsPublished = isPublished;
        Touch(utcNow);
    }
}
