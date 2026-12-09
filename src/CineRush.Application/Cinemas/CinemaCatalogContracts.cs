using CineRush.Application.Movies.DTOs;

namespace CineRush.Application.Cinemas;

public sealed record CinemaListItemDto(
    Guid Id,
    string Name,
    string City,
    string Address,
    string? Phone,
    string? ImageUrl,
    double? Latitude,
    double? Longitude,
    string OpeningHours,
    int AuditoriumCount,
    int UpcomingShowtimeCount,
    double? DistanceKm = null);

public sealed record CinemaMovieShowtimesDto(
    Guid MovieId,
    string MovieTitle,
    string MovieSlug,
    string? PosterUrl,
    string RatingLabel,
    int DurationMinutes,
    string Format,
    IReadOnlyCollection<ShowtimeSummaryDto> Showtimes,
    string Language = "");

public sealed record CinemaDetailDto(
    Guid Id,
    string Name,
    string City,
    string Address,
    string? Phone,
    string? ImageUrl,
    double? Latitude,
    double? Longitude,
    string OpeningHours,
    IReadOnlyCollection<string> AuditoriumNames,
    IReadOnlyCollection<CinemaMovieShowtimesDto> Movies);

public interface ICinemaCatalogService
{
    Task<IReadOnlyCollection<CinemaListItemDto>> GetCinemasAsync(
        string? city = null,
        CancellationToken cancellationToken = default);

    Task<CinemaDetailDto> GetCinemaDetailAsync(
        Guid cinemaId,
        DateOnly? date = null,
        CancellationToken cancellationToken = default);
}
