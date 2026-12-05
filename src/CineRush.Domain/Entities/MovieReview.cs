using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class MovieReview : BaseEntity
{
    public Guid MovieId { get; private set; }
    public Movie Movie { get; private set; } = null!;

    public Guid UserId { get; private set; }
    public int Rating { get; private set; }
    public string Comment { get; private set; } = string.Empty;
    public bool IsVerifiedViewer { get; private set; }
    public bool IsHidden { get; private set; }

    private MovieReview() { }

    public MovieReview(Guid movieId, Guid userId, int rating, string comment, bool isVerifiedViewer = false)
    {
        if (rating is < 1 or > 5)
            throw new DomainException("REVIEW_RATING_INVALID", "Rating must be between 1 and 5.");

        MovieId = movieId;
        UserId = userId;
        Rating = rating;
        Comment = comment?.Trim() ?? string.Empty;
        IsVerifiedViewer = isVerifiedViewer;
    }

    public void Update(int rating, string comment, DateTimeOffset utcNow, bool? isVerifiedViewer = null)
    {
        if (rating is < 1 or > 5)
            throw new DomainException("REVIEW_RATING_INVALID", "Rating must be between 1 and 5.");

        Rating = rating;
        Comment = comment?.Trim() ?? string.Empty;
        if (isVerifiedViewer == true)
            IsVerifiedViewer = true;
        Touch(utcNow);
    }

    public void SetHidden(bool hidden, DateTimeOffset utcNow)
    {
        IsHidden = hidden;
        Touch(utcNow);
    }
}
