using CineRush.Domain.Enums;

namespace CineRush.Application.Movies.DTOs;

public sealed record MovieSummaryDto(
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

public sealed record ShowtimeSummaryDto(
    Guid Id,
    Guid CinemaId,
    string CinemaName,
    string City,
    Guid AuditoriumId,
    string AuditoriumName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    decimal BasePrice,
    int AvailableSeats,
    int TotalSeats);

public sealed record MovieDetailDto(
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
    IReadOnlyCollection<string> Genres,
    IReadOnlyCollection<ShowtimeSummaryDto> UpcomingShowtimes);

public sealed record PagedResult<T>(
    IReadOnlyCollection<T> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}

public sealed record CursorPagedResult<T>(
    IReadOnlyCollection<T> Items,
    int PageSize,
    string? NextCursor,
    bool HasMore);

public enum MovieSearchMode
{
    FtsTrgm = 0,
    NaiveLike = 1
}

public sealed record FeaturedMovieDto(
    Guid Id,
    string Title,
    string Slug,
    string Synopsis,
    string Director,
    int DurationMinutes,
    DateOnly ReleaseDate,
    string RatingLabel,
    string? PosterUrl,
    IReadOnlyCollection<string> Genres);

public sealed record HomeCinemaDto(
    Guid Id,
    string Name,
    string City,
    string Address,
    int AuditoriumCount);

public sealed record HomePromotionDto(
    string Code,
    DiscountType DiscountType,
    decimal DiscountValue,
    decimal MinOrderAmount,
    decimal? MaxDiscountAmount,
    DateTimeOffset ValidTo);

public sealed record HomePageDataDto(
    IReadOnlyCollection<FeaturedMovieDto> FeaturedMovies,
    IReadOnlyCollection<MovieSummaryDto> NowShowing,
    IReadOnlyCollection<MovieSummaryDto> ComingSoon,
    IReadOnlyCollection<MovieSummaryDto> PopularMovies,
    IReadOnlyCollection<HomePromotionDto> ActivePromotions,
    IReadOnlyCollection<HomeCinemaDto> ActiveCinemas);
