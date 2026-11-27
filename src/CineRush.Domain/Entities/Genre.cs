using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class Genre
{
    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;

    public ICollection<MovieGenre> MovieGenres { get; private set; } = new List<MovieGenre>();

    private Genre() { }

    public Genre(string name, string slug)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("GENRE_NAME_REQUIRED", "Genre name is required.");
        if (string.IsNullOrWhiteSpace(slug))
            throw new DomainException("GENRE_SLUG_REQUIRED", "Genre slug is required.");

        Name = name.Trim();
        Slug = slug.Trim().ToLowerInvariant();
    }
}
