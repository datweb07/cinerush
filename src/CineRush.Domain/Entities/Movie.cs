using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class Movie : BaseEntity
{
    public string Title { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public string Synopsis { get; private set; } = string.Empty;
    public string Director { get; private set; } = string.Empty;
    public string CastList { get; private set; } = string.Empty;
    public int DurationMinutes { get; private set; }
    public DateOnly ReleaseDate { get; private set; }
    public MovieStatus Status { get; private set; }
    public string? PosterUrl { get; private set; }
    public string? PosterPublicId { get; private set; }
    public string RatingLabel { get; private set; } = "P";

    public ICollection<MovieGenre> MovieGenres { get; private set; } = new List<MovieGenre>();
    public ICollection<Showtime> Showtimes { get; private set; } = new List<Showtime>();
    public ICollection<MovieReview> Reviews { get; private set; } = new List<MovieReview>();

    private Movie() { }

    public Movie(
        string title,
        string slug,
        string synopsis,
        string director,
        string castList,
        int durationMinutes,
        DateOnly releaseDate,
        MovieStatus status,
        string ratingLabel = "P",
        string? posterUrl = null,
        string? posterPublicId = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("MOVIE_TITLE_REQUIRED", "Movie title is required.");
        if (string.IsNullOrWhiteSpace(slug))
            throw new DomainException("MOVIE_SLUG_REQUIRED", "Movie slug is required.");
        if (durationMinutes <= 0)
            throw new DomainException("MOVIE_DURATION_INVALID", "Movie duration must be greater than zero.");

        Title = title.Trim();
        Slug = slug.Trim().ToLowerInvariant();
        Synopsis = synopsis.Trim();
        Director = director.Trim();
        CastList = castList.Trim();
        DurationMinutes = durationMinutes;
        ReleaseDate = releaseDate;
        Status = status;
        RatingLabel = string.IsNullOrWhiteSpace(ratingLabel) ? "P" : ratingLabel.Trim();
        PosterUrl = posterUrl;
        PosterPublicId = posterPublicId;
    }

    public void UpdatePoster(string? posterUrl, string? posterPublicId, DateTimeOffset utcNow)
    {
        PosterUrl = posterUrl;
        PosterPublicId = posterPublicId;
        Touch(utcNow);
    }

    public void UpdateDetails(
        string title,
        string synopsis,
        string director,
        string castList,
        int durationMinutes,
        DateOnly releaseDate,
        MovieStatus status,
        string ratingLabel,
        DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("MOVIE_TITLE_REQUIRED", "Movie title is required.");
        if (durationMinutes <= 0)
            throw new DomainException("MOVIE_DURATION_INVALID", "Movie duration must be greater than zero.");

        Title = title.Trim();
        Synopsis = synopsis.Trim();
        Director = director.Trim();
        CastList = castList.Trim();
        DurationMinutes = durationMinutes;
        ReleaseDate = releaseDate;
        Status = status;
        RatingLabel = string.IsNullOrWhiteSpace(ratingLabel) ? "P" : ratingLabel.Trim();
        Touch(utcNow);
    }
}
