using CineRush.Application.Cinemas;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.DTOs;
using CineRush.Domain.Common;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Cinemas;

public sealed class CinemaCatalogService : ICinemaCatalogService
{
    private const string CatalogNamespace = "movies";
    private static readonly TimeSpan CinemaListTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan CinemaDetailTtl = TimeSpan.FromSeconds(45);

    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ICacheService _cache;

    public CinemaCatalogService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        ICacheService cache)
    {
        _db = db;
        _clock = clock;
        _cache = cache;
    }

    public async Task<IReadOnlyCollection<CinemaListItemDto>> GetCinemasAsync(
        string? city = null,
        CancellationToken cancellationToken = default)
    {
        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var normalizedCity = (city ?? string.Empty).Trim().ToLowerInvariant();
        var cacheKey = $"cinerush:cinemas:v{version}:list:{normalizedCity}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            ct => QueryCinemasAsync(city, ct),
            CinemaListTtl,
            cancellationToken);
    }

    public async Task<CinemaDetailDto> GetCinemaDetailAsync(
        Guid cinemaId,
        DateOnly? date = null,
        CancellationToken cancellationToken = default)
    {
        var version = await _cache.GetNamespaceVersionAsync(CatalogNamespace, cancellationToken);
        var dateKey = date?.ToString("yyyy-MM-dd") ?? "all";
        var cacheKey = $"cinerush:cinemas:v{version}:detail:{cinemaId:N}:{dateKey}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            ct => QueryCinemaDetailAsync(cinemaId, date, ct),
            CinemaDetailTtl,
            cancellationToken);
    }

    private async Task<IReadOnlyCollection<CinemaListItemDto>> QueryCinemasAsync(
        string? city,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var query = _db.Cinemas.AsNoTracking().Where(c => c.IsActive);

        if (!string.IsNullOrWhiteSpace(city))
        {
            var term = city.Trim();
            query = query.Where(c => EF.Functions.ILike(c.City, term));
        }

        return await query
            .OrderBy(c => c.City)
            .ThenBy(c => c.Name)
            .Select(c => new CinemaListItemDto(
                c.Id,
                c.Name,
                c.City,
                c.Address,
                c.Phone,
                c.ImageUrl,
                c.Latitude,
                c.Longitude,
                c.OpeningHours,
                c.Auditoriums.Count,
                c.Auditoriums
                    .SelectMany(a => a.Showtimes)
                    .Count(s => s.Status == ShowtimeStatus.Scheduled && s.EndsAt > now)))
            .ToListAsync(cancellationToken);
    }

    private async Task<CinemaDetailDto> QueryCinemaDetailAsync(
        Guid cinemaId,
        DateOnly? date,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        var cinema = await _db.Cinemas
            .AsNoTracking()
            .Include(c => c.Auditoriums)
            .FirstOrDefaultAsync(c => c.Id == cinemaId && c.IsActive, cancellationToken);

        if (cinema is null)
            throw new DomainException("CINEMA_NOT_FOUND", "Không tìm thấy cụm rạp này.");

        var showtimesQuery = _db.Showtimes
            .AsNoTracking()
            .Where(s =>
                s.Auditorium.CinemaId == cinemaId &&
                s.Status == ShowtimeStatus.Scheduled &&
                s.EndsAt > now);

        if (date.HasValue)
        {
            // Vietnam timezone UTC+7 day boundary
            var offset = TimeSpan.FromHours(7);
            var startLocal = new DateTimeOffset(date.Value.ToDateTime(TimeOnly.MinValue), offset);
            var endLocal = startLocal.AddDays(1);
            showtimesQuery = showtimesQuery.Where(s => s.StartsAt >= startLocal.ToUniversalTime() && s.StartsAt < endLocal.ToUniversalTime());
        }

        var rawShowtimes = await showtimesQuery
            .OrderBy(s => s.StartsAt)
            .Select(s => new
            {
                s.MovieId,
                MovieTitle = s.Movie.Title,
                MovieSlug = s.Movie.Slug,
                MoviePosterUrl = s.Movie.PosterUrl,
                MovieRatingLabel = s.Movie.RatingLabel,
                MovieDurationMinutes = s.Movie.DurationMinutes,
                MovieFormat = s.Movie.Format,
                MovieLanguage = s.Movie.Language,
                Showtime = new ShowtimeSummaryDto(
                    s.Id,
                    s.Auditorium.CinemaId,
                    cinema.Name,
                    cinema.City,
                    s.AuditoriumId,
                    s.Auditorium.Name,
                    s.StartsAt,
                    s.EndsAt,
                    s.BasePrice,
                    s.ShowtimeSeats.Count(ss =>
                        ss.Status == ShowtimeSeatStatus.Available ||
                        (ss.Status == ShowtimeSeatStatus.Held && ss.HoldExpiresAt != null && ss.HoldExpiresAt <= now)),
                    s.ShowtimeSeats.Count)
            })
            .ToListAsync(cancellationToken);

        var movies = rawShowtimes
            .GroupBy(x => x.MovieId)
            .Select(g =>
            {
                var first = g.First();
                return new CinemaMovieShowtimesDto(
                    first.MovieId,
                    first.MovieTitle,
                    first.MovieSlug,
                    first.MoviePosterUrl,
                    first.MovieRatingLabel,
                    first.MovieDurationMinutes,
                    first.MovieFormat,
                    g.Select(x => x.Showtime).ToArray(),
                    first.MovieLanguage);
            })
            .OrderBy(m => m.MovieTitle)
            .ToArray();

        return new CinemaDetailDto(
            cinema.Id,
            cinema.Name,
            cinema.City,
            cinema.Address,
            cinema.Phone,
            cinema.ImageUrl,
            cinema.Latitude,
            cinema.Longitude,
            cinema.OpeningHours,
            cinema.Auditoriums.OrderBy(a => a.Name).Select(a => a.Name).ToArray(),
            movies);
    }
}
