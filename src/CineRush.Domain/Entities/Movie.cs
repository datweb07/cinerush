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
    public string? BackdropUrl { get; private set; }
    public string? TrailerUrl { get; private set; }
    public string Language { get; private set; } = "Tiếng Anh - Phụ đề Việt";
    public string Format { get; private set; } = "2D";
    public bool IsFeatured { get; private set; }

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
        string? posterPublicId = null,
        string? backdropUrl = null,
        string? trailerUrl = null,
        string? language = null,
        string? format = null,
        bool isFeatured = false)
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
        BackdropUrl = string.IsNullOrWhiteSpace(backdropUrl) ? null : backdropUrl.Trim();
        TrailerUrl = string.IsNullOrWhiteSpace(trailerUrl) ? null : trailerUrl.Trim();
        Language = string.IsNullOrWhiteSpace(language) ? "Tiếng Anh - Phụ đề Việt" : language.Trim();
        Format = string.IsNullOrWhiteSpace(format) ? "2D" : format.Trim();
        IsFeatured = isFeatured;
    }

    public void UpdateMediaAndMetadata(
        string? backdropUrl,
        string? trailerUrl,
        string? language,
        string? format,
        bool isFeatured,
        DateTimeOffset utcNow)
    {
        BackdropUrl = string.IsNullOrWhiteSpace(backdropUrl) ? null : backdropUrl.Trim();
        TrailerUrl = string.IsNullOrWhiteSpace(trailerUrl) ? null : trailerUrl.Trim();
        if (!string.IsNullOrWhiteSpace(language))
            Language = language.Trim();
        if (!string.IsNullOrWhiteSpace(format))
            Format = format.Trim();
        IsFeatured = isFeatured;
        Touch(utcNow);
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
