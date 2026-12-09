using CineRush.Application.Bookings.DTOs;

namespace CineRush.Application.Admin;

public sealed record BannerDto(
    Guid Id,
    string Title,
    string? Subtitle,
    string ImageUrl,
    string? LinkUrl,
    string Placement,
    int SortOrder,
    bool IsActive);

public sealed record CreateBannerRequest(
    string Title,
    string? Subtitle,
    string ImageUrl,
    string? LinkUrl,
    string Placement,
    int SortOrder);

public sealed record CmsPageDto(
    Guid Id,
    string Slug,
    string Title,
    string Content,
    bool IsPublished,
    DateTimeOffset UpdatedAt);

public sealed record UpsertCmsPageRequest(
    string Slug,
    string Title,
    string Content,
    bool IsPublished);

public sealed record FaqItemDto(
    Guid Id,
    string Category,
    string Question,
    string Answer,
    int SortOrder,
    bool IsActive);

public sealed record CreateFaqRequest(
    string Category,
    string Question,
    string Answer,
    int SortOrder);

public sealed record ContactMessageDto(
    Guid Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    string Subject,
    string Message,
    string Status,
    string? AdminReply,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RepliedAt);

public sealed record SubmitContactRequest(
    string FullName,
    string Email,
    string? PhoneNumber,
    string Subject,
    string Message);

public sealed record ReviewReportItemDto(
    Guid ReportId,
    Guid ReviewId,
    Guid MovieId,
    string MovieTitle,
    string ReviewerName,
    int Rating,
    string Comment,
    bool ReviewIsHidden,
    string ReporterName,
    string Reason,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record SystemSettingDto(
    Guid Id,
    string Key,
    string Value,
    string Group,
    string Description,
    DateTimeOffset UpdatedAt);

public sealed record DlqMessageDto(
    string MessageId,
    string RoutingKey,
    int RetryCount,
    string PayloadPreview,
    DateTimeOffset? EnqueuedAt);

public sealed record DlqSnapshotDto(
    bool BrokerConnected,
    string TransportMode,
    int TotalMessages,
    IReadOnlyCollection<DlqMessageDto> Messages);

public sealed record DlqReplayResultDto(
    int ReplayedCount,
    string Message);

public sealed record StaffShowtimeCheckInStatDto(
    Guid ShowtimeId,
    string MovieTitle,
    string CinemaName,
    string AuditoriumName,
    DateTimeOffset StartsAt,
    int TotalSeats,
    int SoldSeats,
    int CheckedInTickets,
    int RemainingTickets);

public sealed record StaffPosSaleRequest(
    Guid ShowtimeId,
    IReadOnlyCollection<Guid> ShowtimeSeatIds,
    string PaymentMethod,
    string? VoucherCode = null);

public interface ICmsAndSettingsService
{
    Task<IReadOnlyCollection<BannerDto>> GetBannersAsync(bool activeOnly = false, CancellationToken ct = default);
    Task<BannerDto> CreateBannerAsync(CreateBannerRequest request, CancellationToken ct = default);
    Task ToggleBannerAsync(Guid id, CancellationToken ct = default);
    Task DeleteBannerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyCollection<CmsPageDto>> GetAllPagesAsync(CancellationToken ct = default);
    Task<CmsPageDto?> GetPageBySlugAsync(string slug, CancellationToken ct = default);
    Task<CmsPageDto> UpsertPageAsync(UpsertCmsPageRequest request, CancellationToken ct = default);

    Task<IReadOnlyCollection<FaqItemDto>> GetFaqsAsync(bool activeOnly = false, CancellationToken ct = default);
    Task<FaqItemDto> CreateFaqAsync(CreateFaqRequest request, CancellationToken ct = default);
    Task ToggleFaqAsync(Guid id, CancellationToken ct = default);
    Task DeleteFaqAsync(Guid id, CancellationToken ct = default);

    Task<ContactMessageDto> SubmitContactAsync(SubmitContactRequest request, CancellationToken ct = default);
    Task<IReadOnlyCollection<ContactMessageDto>> GetContactMessagesAsync(string? status = null, CancellationToken ct = default);
    Task ReplyContactMessageAsync(Guid id, string reply, CancellationToken ct = default);

    Task<IReadOnlyCollection<ReviewReportItemDto>> GetReviewReportsAsync(string? status = null, CancellationToken ct = default);
    Task ResolveReviewReportAsync(Guid reportId, bool hideReview, CancellationToken ct = default);

    Task<IReadOnlyCollection<SystemSettingDto>> GetAllSettingsAsync(CancellationToken ct = default);
    Task<string?> GetSettingAsync(string key, CancellationToken ct = default);
    Task UpdateSettingAsync(string key, string value, CancellationToken ct = default);

    Task<byte[]> ExportRevenueReportCsvAsync(DateOnly? fromDate = null, DateOnly? toDate = null, CancellationToken ct = default);
}

public interface IDlqManagementService
{
    Task<DlqSnapshotDto> PeekDlqAsync(int maxCount = 20, CancellationToken ct = default);
    Task<DlqReplayResultDto> ReplayDlqAsync(int maxCount = 20, CancellationToken ct = default);
}

public interface IStaffOperationsService
{
    Task<IReadOnlyCollection<StaffShowtimeCheckInStatDto>> GetTodayShowtimeStatsAsync(CancellationToken ct = default);
    Task RecordCheckInAttemptAsync(Guid? ticketId, Guid? showtimeId, string ticketCode, Guid staffUserId, bool isSuccess, string? failureReason, CancellationToken ct = default);
    Task<BookingDetailDto> CreateCounterPosSaleAsync(Guid staffUserId, StaffPosSaleRequest request, CancellationToken ct = default);
}
