using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.DTOs;
using CineRush.Application.Movies.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Movies;

public sealed class MovieRecommendationService : IMovieRecommendationService
{
    private readonly CineRushDbContext _db;
    private readonly ICacheService _cache;

    public MovieRecommendationService(CineRushDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<IReadOnlyCollection<MovieSummaryDto>> GetRecommendedMoviesAsync(
        Guid? userId,
        Guid? excludeMovieId = null,
        int take = 6,
        CancellationToken cancellationToken = default)
    {
        var clampedTake = Math.Clamp(take, 1, 12);
        var cacheKey = $"movies:recommend:{(userId.HasValue ? userId.Value.ToString("N") : "anon")}:{(excludeMovieId.HasValue ? excludeMovieId.Value.ToString("N") : "none")}:{clampedTake}";

        return await _cache.GetOrCreateAsync(
            cacheKey,
            async ct => await ComputeRecommendationsAsync(userId, excludeMovieId, clampedTake, ct),
            TimeSpan.FromMinutes(5),
            cancellationToken);
    }

    private async Task<IReadOnlyCollection<MovieSummaryDto>> ComputeRecommendationsAsync(
        Guid? userId,
        Guid? excludeMovieId,
        int take,
        CancellationToken ct)
    {
        var preferredGenreScores = new Dictionary<int, int>();
        var watchedMovieIds = new HashSet<Guid>();

        if (excludeMovieId.HasValue)
        {
            watchedMovieIds.Add(excludeMovieId.Value);

            // Seed similarity genres from the currently viewed movie (content-based rule)
            var currentMovieGenres = await _db.MovieGenres.AsNoTracking()
                .Where(mg => mg.MovieId == excludeMovieId.Value)
                .Select(mg => mg.GenreId)
                .ToListAsync(ct);

            foreach (var gId in currentMovieGenres)
                preferredGenreScores[gId] = preferredGenreScores.GetValueOrDefault(gId) + 3;
        }

        if (userId.HasValue)
        {
            // History from confirmed bookings (weight = 2)
            var bookedMovieIds = await _db.Bookings.AsNoTracking()
                .Where(b => b.UserId == userId.Value && b.Status == BookingStatus.Confirmed)
                .Select(b => b.Showtime.MovieId)
                .Distinct()
                .ToListAsync(ct);

            foreach (var mid in bookedMovieIds)
                watchedMovieIds.Add(mid);

            if (bookedMovieIds.Count > 0)
            {
                var bookedGenres = await _db.MovieGenres.AsNoTracking()
                    .Where(mg => bookedMovieIds.Contains(mg.MovieId))
                    .Select(mg => mg.GenreId)
                    .ToListAsync(ct);

                foreach (var gId in bookedGenres)
                    preferredGenreScores[gId] = preferredGenreScores.GetValueOrDefault(gId) + 2;
            }

            // Watchlist genres (weight = 1)
            var favMovieIds = await _db.UserFavorites.AsNoTracking()
                .Where(f => f.UserId == userId.Value)
                .Select(f => f.MovieId)
                .ToListAsync(ct);

            if (favMovieIds.Count > 0)
            {
                var favGenres = await _db.MovieGenres.AsNoTracking()
                    .Where(mg => favMovieIds.Contains(mg.MovieId))
                    .Select(mg => mg.GenreId)
                    .ToListAsync(ct);

                foreach (var gId in favGenres)
                    preferredGenreScores[gId] = preferredGenreScores.GetValueOrDefault(gId) + 1;
            }
        }

        var candidates = await _db.Movies.AsNoTracking()
            .Include(m => m.MovieGenres)
                .ThenInclude(mg => mg.Genre)
            .Include(m => m.Reviews)
            .Where(m => m.Status == MovieStatus.NowShowing || m.Status == MovieStatus.ComingSoon)
            .ToListAsync(ct);

        var scored = candidates
            .Where(m => !excludeMovieId.HasValue || m.Id != excludeMovieId.Value)
            .Select(m =>
            {
                var genreScore = m.MovieGenres.Sum(mg => preferredGenreScores.GetValueOrDefault(mg.GenreId));
                var avgRating = m.Reviews.Where(r => !r.IsHidden).Select(r => (double)r.Rating).DefaultIfEmpty(0d).Average();
                var alreadyWatchedPenalty = watchedMovieIds.Contains(m.Id) ? -5d : 0d;
                var nowShowingBoost = m.Status == MovieStatus.NowShowing ? 2d : 0d;
                var totalScore = (genreScore * 3d) + avgRating + nowShowingBoost + alreadyWatchedPenalty;
                return (Movie: m, Score: totalScore, AvgRating: Math.Round(avgRating, 2), ReviewCount: m.Reviews.Count(r => !r.IsHidden));
            })
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Movie.ReleaseDate)
            .Take(take)
            .Select(x => new MovieSummaryDto(
                x.Movie.Id,
                x.Movie.Title,
                x.Movie.Slug,
                x.Movie.Director,
                x.Movie.DurationMinutes,
                x.Movie.ReleaseDate,
                x.Movie.Status,
                x.Movie.RatingLabel,
                x.Movie.PosterUrl,
                x.Movie.MovieGenres.Select(mg => mg.Genre.Name).ToArray(),
                x.Movie.Language,
                x.Movie.Format,
                x.Movie.IsFeatured))
            .ToArray();

        return scored;
    }
}
