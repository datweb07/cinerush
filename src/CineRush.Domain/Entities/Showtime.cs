using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class Showtime : BaseEntity
{
    public Guid MovieId { get; private set; }
    public Movie Movie { get; private set; } = null!;

    public Guid AuditoriumId { get; private set; }
    public Auditorium Auditorium { get; private set; } = null!;

    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public decimal BasePrice { get; private set; }
    public ShowtimeStatus Status { get; private set; } = ShowtimeStatus.Scheduled;
    public bool SalesLocked { get; private set; }

    public ICollection<ShowtimeSeat> ShowtimeSeats { get; private set; } = new List<ShowtimeSeat>();
    public ICollection<Booking> Bookings { get; private set; } = new List<Booking>();

    private Showtime() { }

    public Showtime(Guid movieId, Guid auditoriumId, DateTimeOffset startsAt, DateTimeOffset endsAt, decimal basePrice)
    {
        if (endsAt <= startsAt)
            throw new DomainException("SHOWTIME_RANGE_INVALID", "Showtime end time must be after start time.");
        if (basePrice < 0)
            throw new DomainException("SHOWTIME_PRICE_INVALID", "Showtime base price cannot be negative.");

        MovieId = movieId;
        AuditoriumId = auditoriumId;
        StartsAt = startsAt;
        EndsAt = endsAt;
        BasePrice = basePrice;
        Status = ShowtimeStatus.Scheduled;
    }

    public decimal CalculateSeatPrice(SeatType seatType) => seatType switch
    {
        SeatType.Vip => Math.Round(BasePrice * 1.25m, 0, MidpointRounding.AwayFromZero),
        SeatType.Couple => Math.Round(BasePrice * 2.10m, 0, MidpointRounding.AwayFromZero),
        _ => BasePrice
    };

    public void Cancel(DateTimeOffset utcNow)
    {
        if (Status == ShowtimeStatus.Completed)
            throw new DomainException("SHOWTIME_ALREADY_COMPLETED", "Cannot cancel a completed showtime.");

        Status = ShowtimeStatus.Cancelled;
        Touch(utcNow);
    }

    public void SetSalesLocked(bool locked, DateTimeOffset utcNow)
    {
        SalesLocked = locked;
        Touch(utcNow);
    }

    public void Close(DateTimeOffset utcNow)
    {
        if (Status == ShowtimeStatus.Cancelled)
            throw new DomainException("SHOWTIME_CANCELLED", "Không thể đóng suất chiếu đã hủy.");

        Status = ShowtimeStatus.Completed;
        SalesLocked = true;
        Touch(utcNow);
    }
}
