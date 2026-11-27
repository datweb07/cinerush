namespace CineRush.Domain.Entities;

public class MovieGenre
{
    public Guid MovieId { get; private set; }
    public Movie Movie { get; private set; } = null!;

    public int GenreId { get; private set; }
    public Genre Genre { get; private set; } = null!;

    private MovieGenre() { }

    public MovieGenre(Guid movieId, int genreId)
    {
        MovieId = movieId;
        GenreId = genreId;
    }
}
