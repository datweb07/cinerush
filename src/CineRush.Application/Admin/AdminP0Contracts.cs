using CineRush.Application.Bookings.DTOs;
using CineRush.Domain.Enums;

namespace CineRush.Application.Admin;

public sealed record CinemaRevenuePointDto(string CinemaName, decimal Revenue, int TicketsSold);
public sealed record PeakHourPointDto(int Hour, string Label, int BookingsCount, int TicketsSold);
public sealed record BookingStatusCountDto(BookingStatus Status, string Label, int Count, decimal Amount);

public sealed record AdminEnhancedDashboardDto(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal PeriodRevenue,
    decimal PreviousPeriodRevenue,
    double RevenueGrowthPercent,
    int PeriodConfirmedBookings,
    int PreviousPeriodBookings,
    int PeriodTicketsSold,
    double AverageOccupancyPercent,
    int ActiveMoviesCount,
    int TotalUsersCount,
    IReadOnlyCollection<DailyRevenuePointDto> RevenueByDay,
    IReadOnlyCollection<MovieRevenuePointDto> TopMovies,
    IReadOnlyCollection<CinemaRevenuePointDto> TopCinemas,
    IReadOnlyCollection<PeakHourPointDto> PeakHours,
    IReadOnlyCollection<BookingStatusCountDto> BookingStatusBreakdown,
    IReadOnlyCollection<ShowtimeOccupancyPointDto> ShowtimeOccupancy);

public sealed record AdminMovieEditDto(
    Guid Id,
    string Title,
    string Slug,
    string Synopsis,
    string Director,
    string CastList,
    int DurationMinutes,
    DateOnly ReleaseDate,
    MovieStatus Status,
    string RatingLabel,
    string? PosterUrl,
    string? BackdropUrl,
    string? TrailerUrl,
    string Language,
    string Format,
    bool IsFeatured,
    IReadOnlyCollection<int> GenreIds);

public sealed record AdminMovieFullUpdateRequest(
    string Title,
    string Slug,
    string Synopsis,
    string Director,
    string CastList,
    int DurationMinutes,
    DateOnly ReleaseDate,
    MovieStatus Status,
    string RatingLabel,
    string? BackdropUrl,
    string? TrailerUrl,
    string Language,
    string Format,
    bool IsFeatured,
    IReadOnlyCollection<int>? GenreIds);

public sealed record PricingRuleDto(
    Guid Id,
    string Name,
    bool WeekendOnly,
    int? StartHour,
    int? EndHour,
    decimal Multiplier,
    decimal FlatAdjustment,
    int Priority,
    bool IsActive);

public sealed record CreatePricingRuleRequest(
    string Name,
    bool WeekendOnly,
    int? StartHour,
    int? EndHour,
    decimal Multiplier,
    decimal FlatAdjustment,
    int Priority);

public sealed record BulkCreateShowtimesRequest(
    Guid MovieId,
    Guid AuditoriumId,
    DateOnly StartDate,
    DateOnly EndDate,
    IReadOnlyCollection<string> TimeSlots,
    decimal BasePrice,
    bool ApplyPricingRules = true);

public sealed record BulkCreateShowtimesResult(
    int CreatedCount,
    int SkippedOverlapCount,
    IReadOnlyCollection<AdminShowtimeDto> CreatedShowtimes);

public sealed record AdminUserItemDto(
    Guid Id,
    string Email,
    string FullName,
    string? PhoneNumber,
    bool EmailConfirmed,
    bool IsLockedOut,
    int LoyaltyPoints,
    IReadOnlyCollection<string> Roles,
    DateTimeOffset CreatedAt);

public sealed record AdminFoodItemDto(
    Guid Id,
    string Name,
    string Description,
    string Category,
    decimal Price,
    string? ImageUrl,
    int SortOrder,
    bool IsActive);

public sealed record AdminFoodItemRequest(
    string Name,
    string Description,
    string Category,
    decimal Price,
    string? ImageUrl,
    int SortOrder,
    bool IsActive);

public sealed record AuditLogDto(
    Guid Id,
    Guid? ActorUserId,
    string ActorEmail,
    string Action,
    string EntityType,
    string? EntityId,
    string Summary,
    string? IpAddress,
    DateTimeOffset CreatedAt);

public interface IAuditLogService
{
    Task LogAsync(
        Guid? actorUserId,
        string actorEmail,
        string action,
        string entityType,
        string? entityId,
        string summary,
        string? metadataJson = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<AuditLogDto>> GetLogsAsync(
        string? entityType = null,
        string? search = null,
        int take = 100,
        CancellationToken cancellationToken = default);
}

public interface IAdminOperationsService
{
    Task<AdminEnhancedDashboardDto> GetEnhancedDashboardAsync(
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);

    Task<AdminMovieEditDto> GetMovieForEditAsync(Guid movieId, CancellationToken cancellationToken = default);
    Task UpdateMovieFullAsync(Guid movieId, AdminMovieFullUpdateRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<PricingRuleDto>> GetPricingRulesAsync(CancellationToken cancellationToken = default);
    Task<PricingRuleDto> CreatePricingRuleAsync(CreatePricingRuleRequest request, CancellationToken cancellationToken = default);
    Task<PricingRuleDto> TogglePricingRuleAsync(Guid ruleId, CancellationToken cancellationToken = default);
    Task DeletePricingRuleAsync(Guid ruleId, CancellationToken cancellationToken = default);

    Task<BulkCreateShowtimesResult> BulkCreateShowtimesAsync(
        BulkCreateShowtimesRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<BookingDetailDto>> SearchBookingsAsync(
        string? search = null,
        BookingStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int take = 100,
        CancellationToken cancellationToken = default);

    Task<byte[]> ExportBookingsCsvAsync(
        string? search = null,
        BookingStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<AdminUserItemDto>> GetUsersAsync(
        string? search = null,
        string? role = null,
        int take = 100,
        CancellationToken cancellationToken = default);

    Task<bool> ToggleUserLockAsync(Guid targetUserId, Guid actorUserId, CancellationToken cancellationToken = default);
    Task ChangeUserRoleAsync(Guid targetUserId, string newRole, Guid actorUserId, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<AdminFoodItemDto>> GetAllFoodItemsAsync(CancellationToken cancellationToken = default);
    Task<AdminFoodItemDto> CreateFoodItemAsync(AdminFoodItemRequest request, CancellationToken cancellationToken = default);
    Task<AdminFoodItemDto> UpdateFoodItemAsync(Guid foodItemId, AdminFoodItemRequest request, CancellationToken cancellationToken = default);
    Task<AdminFoodItemDto> ToggleFoodItemActiveAsync(Guid foodItemId, CancellationToken cancellationToken = default);
}
