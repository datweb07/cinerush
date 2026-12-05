using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class UserFavorite : BaseEntity
{
    public Guid UserId { get; private set; }
    public Guid MovieId { get; private set; }
    public Movie Movie { get; private set; } = null!;
    public bool NotifyOnRelease { get; private set; }
    public DateTimeOffset? NotifiedAt { get; private set; }

    private UserFavorite() { }

    public UserFavorite(Guid userId, Guid movieId, bool notifyOnRelease = true)
    {
        if (userId == Guid.Empty)
            throw new DomainException("FAVORITE_USER_REQUIRED", "User is required.");
        if (movieId == Guid.Empty)
            throw new DomainException("FAVORITE_MOVIE_REQUIRED", "Movie is required.");

        UserId = userId;
        MovieId = movieId;
        NotifyOnRelease = notifyOnRelease;
    }

    public void SetNotifyOnRelease(bool enabled, DateTimeOffset utcNow)
    {
        NotifyOnRelease = enabled;
        if (!enabled)
            NotifiedAt = null;
        Touch(utcNow);
    }

    public void MarkNotified(DateTimeOffset utcNow)
    {
        NotifiedAt = utcNow;
        Touch(utcNow);
    }
}
