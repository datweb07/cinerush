using CineRush.Domain.Enums;

namespace CineRush.Application.Watchlist;

public sealed record WatchlistItemDto(
    Guid FavoriteId,
    Guid MovieId,
    string Title,
    string Slug,
    string? PosterUrl,
    string AgeRating,
    int DurationMinutes,
    MovieStatus Status,
    DateOnly ReleaseDate,
    bool NotifyOnRelease,
    DateTimeOffset AddedAt);

public sealed record ToggleWatchlistResult(
    bool IsInWatchlist,
    bool NotifyOnRelease);

public interface IWatchlistService
{
    Task<IReadOnlyCollection<WatchlistItemDto>> GetUserWatchlistAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> IsInWatchlistAsync(Guid userId, Guid movieId, CancellationToken cancellationToken = default);
    Task<ToggleWatchlistResult> ToggleAsync(Guid userId, Guid movieId, bool notifyOnRelease = true, CancellationToken cancellationToken = default);
    Task<bool> UpdateNotifyPreferenceAsync(Guid userId, Guid movieId, bool notifyOnRelease, CancellationToken cancellationToken = default);
    Task<int> NotifyWatchersOnReleaseAsync(Guid movieId, CancellationToken cancellationToken = default);
}
