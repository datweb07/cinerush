using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class Auditorium : BaseEntity
{
    public Guid CinemaId { get; private set; }
    public Cinema Cinema { get; private set; } = null!;

    public string Name { get; private set; } = string.Empty;
    public int TotalRows { get; private set; }
    public int TotalCols { get; private set; }

    public ICollection<Seat> Seats { get; private set; } = new List<Seat>();
    public ICollection<Showtime> Showtimes { get; private set; } = new List<Showtime>();

    private Auditorium() { }

    public Auditorium(Guid cinemaId, string name, int totalRows, int totalCols)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("AUDITORIUM_NAME_REQUIRED", "Auditorium name is required.");
        if (totalRows <= 0 || totalCols <= 0)
            throw new DomainException("AUDITORIUM_DIMENSIONS_INVALID", "Rows and columns must be greater than zero.");

        CinemaId = cinemaId;
        Name = name.Trim();
        TotalRows = totalRows;
        TotalCols = totalCols;
    }
}
