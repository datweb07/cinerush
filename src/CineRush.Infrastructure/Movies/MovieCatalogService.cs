using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.DTOs;
using CineRush.Application.Movies.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Movies;

public sealed class MovieCatalogService : IMovieCatalogService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;

    public MovieCatalogService(CineRushDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PagedResult<MovieSummaryDto>> GetMoviesAsync(
        MovieStatus? status,
        string? search,
        string? genreSlug,
        int page = 1,
        int pageSize = 12,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _db.Movies.AsNoTracking().AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(m => m.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            // Baseline ILIKE search (benchmarked against PostgreSQL FTS + pg_trgm GIN in Phase 5)
            query = query.Where(m =>
                EF.Functions.ILike(m.Title, pattern) ||
                EF.Functions.ILike(m.Director, pattern) ||
                EF.Functions.ILike(m.CastList, pattern));
        }

        if (!string.IsNullOrWhiteSpace(genreSlug))
        {
            var slug = genreSlug.Trim().ToLowerInvariant();
            query = query.Where(m => m.MovieGenres.Any(mg => mg.Genre.Slug == slug));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(m => m.ReleaseDate)
            .ThenBy(m => m.Title)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new MovieSummaryDto(
                m.Id,
                m.Title,
                m.Slug,
                m.Director,
                m.DurationMinutes,
                m.ReleaseDate,
                m.Status,
                m.RatingLabel,
                m.PosterUrl,
                m.MovieGenres.Select(mg => mg.Genre.Name).ToArray()))
            .ToListAsync(cancellationToken);

        return new PagedResult<MovieSummaryDto>(items, page, pageSize, totalCount);
    }

    public async Task<MovieDetailDto> GetMovieDetailAsync(Guid movieId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        var movie = await _db.Movies
            .AsNoTracking()
            .Include(m => m.MovieGenres).ThenInclude(mg => mg.Genre)
            .FirstOrDefaultAsync(m => m.Id == movieId, cancellationToken);

        if (movie is null)
            throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        var showtimes = await _db.Showtimes
            .AsNoTracking()
            .Where(s => s.MovieId == movieId && s.Status == ShowtimeStatus.Scheduled && s.EndsAt > now)
            .OrderBy(s => s.StartsAt)
            .Select(s => new ShowtimeSummaryDto(
                s.Id,
                s.Auditorium.CinemaId,
                s.Auditorium.Cinema.Name,
                s.Auditorium.Cinema.City,
                s.AuditoriumId,
                s.Auditorium.Name,
                s.StartsAt,
                s.EndsAt,
                s.BasePrice,
                s.ShowtimeSeats.Count(ss =>
                    ss.Status == ShowtimeSeatStatus.Available ||
                    (ss.Status == ShowtimeSeatStatus.Held && ss.HoldExpiresAt != null && ss.HoldExpiresAt <= now)),
                s.ShowtimeSeats.Count))
            .ToListAsync(cancellationToken);

        return new MovieDetailDto(
            movie.Id,
            movie.Title,
            movie.Slug,
            movie.Synopsis,
            movie.Director,
            movie.CastList,
            movie.DurationMinutes,
            movie.ReleaseDate,
            movie.Status,
            movie.RatingLabel,
            movie.PosterUrl,
            movie.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
            showtimes);
    }
}
