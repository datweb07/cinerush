using CineRush.Application.Bookings.DTOs;
using CineRush.Domain.Enums;
using FluentValidation;

namespace CineRush.Application.Admin;

public sealed record AdminMovieRequest(
    string Title,
    string Slug,
    string Synopsis,
    string Director,
    string CastList,
    int DurationMinutes,
    DateOnly ReleaseDate,
    MovieStatus Status,
    string RatingLabel,
    IReadOnlyCollection<int>? GenreIds);

public sealed record GenreDto(int Id, string Name, string Slug);

public sealed record AdminMovieListItemDto(
    Guid Id,
    string Title,
    string Slug,
    string Director,
    int DurationMinutes,
    DateOnly ReleaseDate,
    MovieStatus Status,
    string RatingLabel,
    string? PosterUrl,
    IReadOnlyCollection<string> Genres);

public sealed record CreateCinemaRequest(string Name, string City, string Address);

public sealed record CreateAuditoriumRequest(
    Guid CinemaId,
    string Name,
    int TotalRows,
    int TotalCols,
    int VipFromRow = 4,
    int CoupleFromRow = 6);

public sealed record AuditoriumSummaryDto(
    Guid Id,
    Guid CinemaId,
    string CinemaName,
    string Name,
    int TotalRows,
    int TotalCols,
    int ActiveSeatCount);

public sealed record CinemaWithAuditoriumsDto(
    Guid Id,
    string Name,
    string City,
    string Address,
    bool IsActive,
    IReadOnlyCollection<AuditoriumSummaryDto> Auditoriums);

public sealed record SeatLayoutItemDto(
    Guid SeatId,
    string RowLabel,
    int ColNumber,
    string SeatCode,
    SeatType SeatType,
    bool IsActive,
    bool IsAccessible = false);

public sealed record AuditoriumSeatLayoutDto(
    Guid AuditoriumId,
    string CinemaName,
    string AuditoriumName,
    int TotalRows,
    int TotalCols,
    IReadOnlyCollection<SeatLayoutItemDto> Seats,
    string Experience = "Standard",
    double? ScreenWidthM = null,
    double? ScreenHeightM = null,
    double? ScreenCurvature = null,
    double? ScreenDistanceM = null,
    double? RowPitchM = null,
    double? SeatPitchM = null,
    double? RiserHeightM = null,
    IReadOnlyCollection<int>? AisleAfterColumns = null,
    int LayoutVersion = 1);

public sealed record UpdateAuditoriumGeometryRequest(
    string? Experience,
    double? ScreenWidthM,
    double? ScreenHeightM,
    double? ScreenCurvature,
    double? ScreenDistanceM,
    double? RowPitchM,
    double? SeatPitchM,
    double? RiserHeightM,
    IReadOnlyCollection<int>? AisleAfterColumns);

public sealed record UpdateSeatItemRequest(Guid SeatId, SeatType SeatType, bool IsActive, bool IsAccessible = false);
public sealed record UpdateSeatLayoutRequest(
    IReadOnlyCollection<UpdateSeatItemRequest> Seats,
    UpdateAuditoriumGeometryRequest? Geometry = null);

public sealed record CreateShowtimeRequest(
    Guid MovieId,
    Guid AuditoriumId,
    DateTimeOffset StartsAt,
    decimal BasePrice);

public sealed record AdminShowtimeDto(
    Guid Id,
    Guid MovieId,
    string MovieTitle,
    string CinemaName,
    string AuditoriumName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    decimal BasePrice,
    ShowtimeStatus Status,
    int SoldSeats,
    int TotalSeats);

public sealed record CreateVoucherRequest(
    string Code,
    DiscountType DiscountType,
    decimal DiscountValue,
    decimal MinOrderAmount,
    decimal? MaxDiscountAmount,
    int UsageLimit,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidTo);

public sealed record AdminVoucherDto(
    Guid Id,
    string Code,
    DiscountType DiscountType,
    decimal DiscountValue,
    decimal MinOrderAmount,
    decimal? MaxDiscountAmount,
    int UsageLimit,
    int UsedCount,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidTo,
    bool IsActive);

public sealed record DailyRevenuePointDto(string DateLabel, decimal Revenue, int BookingsCount);
public sealed record MovieRevenuePointDto(string MovieTitle, decimal Revenue, int TicketsSold);
public sealed record ShowtimeOccupancyPointDto(string Label, int SoldSeats, int TotalSeats, double OccupancyPercent);

public sealed record AdminDashboardDto(
    decimal TotalRevenue,
    int ConfirmedBookings,
    int TotalTicketsSold,
    double AverageOccupancyPercent,
    int ActiveMoviesCount,
    IReadOnlyCollection<DailyRevenuePointDto> RevenueByDay,
    IReadOnlyCollection<MovieRevenuePointDto> TopMovies,
    IReadOnlyCollection<ShowtimeOccupancyPointDto> ShowtimeOccupancy);

public interface IAdminManagementService
{
    Task<AdminDashboardDto> GetDashboardAnalyticsAsync(int days = 14, CancellationToken cancellationToken = default);
    Task<IReadOnlyCollection<GenreDto>> GetGenresAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyCollection<AdminMovieListItemDto>> GetMoviesAsync(CancellationToken cancellationToken = default);
    Task<AdminMovieListItemDto> CreateMovieAsync(AdminMovieRequest request, CancellationToken cancellationToken = default);
    Task<AdminMovieListItemDto> UpdateMovieAsync(Guid movieId, AdminMovieRequest request, CancellationToken cancellationToken = default);
    Task<string> UploadMoviePosterAsync(Guid movieId, Stream content, string fileName, CancellationToken cancellationToken = default);
    Task DeleteMovieAsync(Guid movieId, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<CinemaWithAuditoriumsDto>> GetCinemasAsync(CancellationToken cancellationToken = default);
    Task<CinemaWithAuditoriumsDto> CreateCinemaAsync(CreateCinemaRequest request, CancellationToken cancellationToken = default);
    Task<AuditoriumSummaryDto> CreateAuditoriumAsync(CreateAuditoriumRequest request, CancellationToken cancellationToken = default);
    Task<AuditoriumSeatLayoutDto> GetSeatLayoutAsync(Guid auditoriumId, CancellationToken cancellationToken = default);
    Task<AuditoriumSeatLayoutDto> UpdateSeatLayoutAsync(Guid auditoriumId, UpdateSeatLayoutRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<AdminShowtimeDto>> GetShowtimesAsync(CancellationToken cancellationToken = default);
    Task<AdminShowtimeDto> CreateShowtimeAsync(CreateShowtimeRequest request, CancellationToken cancellationToken = default);
    Task CancelShowtimeAsync(Guid showtimeId, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<AdminVoucherDto>> GetVouchersAsync(CancellationToken cancellationToken = default);
    Task<AdminVoucherDto> CreateVoucherAsync(CreateVoucherRequest request, CancellationToken cancellationToken = default);
    Task<AdminVoucherDto> ToggleVoucherActiveAsync(Guid voucherId, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<BookingDetailDto>> GetRecentBookingsAsync(int limit = 50, CancellationToken cancellationToken = default);
}

public sealed class AdminMovieRequestValidator : AbstractValidator<AdminMovieRequest>
{
    public AdminMovieRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(220);
        RuleFor(x => x.Director).NotEmpty().MaximumLength(150);
        RuleFor(x => x.DurationMinutes).InclusiveBetween(10, 400);
        RuleFor(x => x.RatingLabel).NotEmpty().MaximumLength(16);
    }
}

public sealed class CreateShowtimeRequestValidator : AbstractValidator<CreateShowtimeRequest>
{
    public CreateShowtimeRequestValidator()
    {
        RuleFor(x => x.MovieId).NotEmpty();
        RuleFor(x => x.AuditoriumId).NotEmpty();
        RuleFor(x => x.BasePrice).GreaterThanOrEqualTo(0);
    }
}

public sealed class CreateVoucherRequestValidator : AbstractValidator<CreateVoucherRequest>
{
    public CreateVoucherRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50);
        RuleFor(x => x.DiscountValue).GreaterThan(0);
        RuleFor(x => x.ValidTo).GreaterThan(x => x.ValidFrom);
    }
}
