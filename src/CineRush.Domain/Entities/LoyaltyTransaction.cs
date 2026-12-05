using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class LoyaltyTransaction : BaseEntity
{
    public Guid UserId { get; private set; }
    public Guid? BookingId { get; private set; }
    public string Type { get; private set; } = "Earn";
    public int PointsDelta { get; private set; }
    public int BalanceAfter { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public string? IdempotencyKey { get; private set; }

    private LoyaltyTransaction() { }

    public LoyaltyTransaction(
        Guid userId,
        string type,
        int pointsDelta,
        int balanceAfter,
        string description,
        Guid? bookingId = null,
        string? idempotencyKey = null)
    {
        if (userId == Guid.Empty)
            throw new DomainException("LOYALTY_USER_REQUIRED", "User is required.");
        if (pointsDelta == 0)
            throw new DomainException("LOYALTY_DELTA_INVALID", "Points delta cannot be zero.");
        if (balanceAfter < 0)
            throw new DomainException("INSUFFICIENT_LOYALTY_POINTS", "Loyalty points balance cannot be negative.");
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainException("LOYALTY_DESCRIPTION_REQUIRED", "Description is required.");

        UserId = userId;
        BookingId = bookingId;
        Type = string.IsNullOrWhiteSpace(type) ? "Earn" : type.Trim();
        PointsDelta = pointsDelta;
        BalanceAfter = balanceAfter;
        Description = description.Trim();
        IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
    }
}
