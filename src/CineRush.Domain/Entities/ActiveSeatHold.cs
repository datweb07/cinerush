namespace CineRush.Domain.Entities;

/// <summary>
/// Dedicated unique-key lock row used by the 'UniqueConstraint' double-booking prevention strategy.
/// PostgreSQL enforces mutual exclusion via PRIMARY KEY (showtime_seat_id) and SQLSTATE 23505.
/// </summary>
public class ActiveSeatHold
{
    public Guid ShowtimeSeatId { get; private set; }
    public ShowtimeSeat ShowtimeSeat { get; private set; } = null!;

    public Guid UserId { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private ActiveSeatHold() { }

    public ActiveSeatHold(Guid showtimeSeatId, Guid userId, DateTimeOffset expiresAt, DateTimeOffset createdAt)
    {
        ShowtimeSeatId = showtimeSeatId;
        UserId = userId;
        ExpiresAt = expiresAt;
        CreatedAt = createdAt;
    }

    public void ExtendExpiration(DateTimeOffset newExpiresAt)
    {
        if (newExpiresAt > ExpiresAt)
            ExpiresAt = newExpiresAt;
    }
}
