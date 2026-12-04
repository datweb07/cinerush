namespace CineRush.Web.Models;

public sealed class CinemaBrandOptions
{
    public const string SectionName = "CinemaBrand";

    public string Name { get; set; } = "CineRush";
    public string Tagline { get; set; } = "Trải nghiệm điện ảnh đỉnh cao mỗi ngày";
    public string Hotline { get; set; } = "1900 6868";
    public string SupportEmail { get; set; } = "hotro@cinerush.vn";
    public string Address { get; set; } = "123 Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh";
    public string WorkingHours { get; set; } = "08:00 – 23:30 (Tất cả các ngày trong tuần, kể cả lễ Tết)";
    public string FacebookUrl { get; set; } = "https://facebook.com";
    public string InstagramUrl { get; set; } = "https://instagram.com";
    public string YoutubeUrl { get; set; } = "https://youtube.com";
}

public sealed record BreadcrumbItem(string Label, string? Url = null);

public sealed record EmptyStateViewModel(
    string Title,
    string Description,
    string? ActionLabel = null,
    string? ActionUrl = null);

public sealed record PaginationViewModel(
    int CurrentPage,
    int TotalPages,
    Func<int, string> PageUrlBuilder);

public sealed record RatingStarsViewModel(
    double Rating,
    int? TotalReviews = null,
    bool Compact = false);

public sealed record StatusCodeViewModel(
    int StatusCode,
    string Title,
    string Description,
    string? OriginalPath = null);
