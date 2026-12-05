using CineRush.Application.Common.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Application.Watchlist;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Watchlist;

public sealed class WatchlistService : IWatchlistService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly INotificationService _notificationService;

    public WatchlistService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        INotificationService notificationService)
    {
        _db = db;
        _clock = clock;
        _notificationService = notificationService;
    }

    public async Task<IReadOnlyCollection<WatchlistItemDto>> GetUserWatchlistAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _db.UserFavorites.AsNoTracking()
            .Include(f => f.Movie)
            .Where(f => f.UserId == userId)
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => new WatchlistItemDto(
                f.Id,
                f.MovieId,
                f.Movie.Title,
                f.Movie.Slug,
                f.Movie.PosterUrl,
                f.Movie.RatingLabel,
                f.Movie.DurationMinutes,
                f.Movie.Status,
                f.Movie.ReleaseDate,
                f.NotifyOnRelease,
                f.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsInWatchlistAsync(Guid userId, Guid movieId, CancellationToken cancellationToken = default)
    {
        return _db.UserFavorites.AsNoTracking()
            .AnyAsync(f => f.UserId == userId && f.MovieId == movieId, cancellationToken);
    }

    public async Task<ToggleWatchlistResult> ToggleAsync(
        Guid userId,
        Guid movieId,
        bool notifyOnRelease = true,
        CancellationToken cancellationToken = default)
    {
        var movieExists = await _db.Movies.AsNoTracking().AnyAsync(m => m.Id == movieId, cancellationToken);
        if (!movieExists)
            throw new DomainException("MOVIE_NOT_FOUND", "Không tìm thấy phim.");

        var existing = await _db.UserFavorites
            .FirstOrDefaultAsync(f => f.UserId == userId && f.MovieId == movieId, cancellationToken);

        if (existing is not null)
        {
            _db.UserFavorites.Remove(existing);
            await _db.SaveChangesAsync(cancellationToken);
            return new ToggleWatchlistResult(false, false);
        }

        var favorite = new UserFavorite(userId, movieId, notifyOnRelease);
        _db.UserFavorites.Add(favorite);
        await _db.SaveChangesAsync(cancellationToken);
        return new ToggleWatchlistResult(true, favorite.NotifyOnRelease);
    }

    public async Task<bool> UpdateNotifyPreferenceAsync(
        Guid userId,
        Guid movieId,
        bool notifyOnRelease,
        CancellationToken cancellationToken = default)
    {
        var existing = await _db.UserFavorites
            .FirstOrDefaultAsync(f => f.UserId == userId && f.MovieId == movieId, cancellationToken);

        if (existing is null)
            return false;

        existing.SetNotifyOnRelease(notifyOnRelease, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<int> NotifyWatchersOnReleaseAsync(Guid movieId, CancellationToken cancellationToken = default)
    {
        var movie = await _db.Movies.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == movieId, cancellationToken);
        if (movie is null)
            return 0;

        var pendingWatchers = await _db.UserFavorites
            .Where(f => f.MovieId == movieId && f.NotifyOnRelease && f.NotifiedAt == null)
            .ToListAsync(cancellationToken);

        if (pendingWatchers.Count == 0)
            return 0;

        var now = _clock.UtcNow;
        foreach (var watcher in pendingWatchers)
        {
            await _notificationService.CreateAsync(
                watcher.UserId,
                "MovieReleaseReminder",
                $"Phim \"{movie.Title}\" đã mở bán vé!",
                $"Suất chiếu cho phim \"{movie.Title}\" đã sẵn sàng. Đặt chỗ đẹp ngay hôm nay!",
                $"/phim/{movie.Slug}",
                cancellationToken);
            watcher.MarkNotified(now);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return pendingWatchers.Count;
    }
}
