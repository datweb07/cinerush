using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class ShowtimeSeat : BaseEntity
{
    public static readonly TimeSpan DefaultHoldDuration = TimeSpan.FromMinutes(8);

    public Guid ShowtimeId { get; private set; }
    public Showtime Showtime { get; private set; } = null!;

    public Guid SeatId { get; private set; }
    public Seat Seat { get; private set; } = null!;

    public ShowtimeSeatStatus Status { get; private set; } = ShowtimeSeatStatus.Available;
    public decimal Price { get; private set; }

    public Guid? HeldByUserId { get; private set; }
    public DateTimeOffset? HoldExpiresAt { get; private set; }
    public bool HoldExtended { get; private set; }

    public Guid? BookingId { get; private set; }
    public Booking? Booking { get; private set; }

    /// <summary>
    /// Mapped to PostgreSQL system column 'xmin' for optimistic concurrency control.
    /// </summary>
    public uint RowVersion { get; private set; }

    private ShowtimeSeat() { }

    public ShowtimeSeat(Guid showtimeId, Guid seatId, decimal price)
    {
        if (price < 0)
            throw new DomainException("SEAT_PRICE_INVALID", "Seat price cannot be negative.");

        ShowtimeId = showtimeId;
        SeatId = seatId;
        Price = price;
        Status = ShowtimeSeatStatus.Available;
    }

    /// <summary>
    /// Lazy expiry check: guarantees cold-start resilience even if sweeper or Redis TTL was missed.
    /// </summary>
    public bool IsEffectivelyAvailable(DateTimeOffset utcNow) =>
        Status == ShowtimeSeatStatus.Available ||
        (Status == ShowtimeSeatStatus.Held && HoldExpiresAt.HasValue && HoldExpiresAt.Value <= utcNow);

    public ShowtimeSeatStatus GetEffectiveStatus(DateTimeOffset utcNow) =>
        IsEffectivelyAvailable(utcNow) ? ShowtimeSeatStatus.Available : Status;

    public void Hold(Guid userId, DateTimeOffset utcNow, TimeSpan? holdDuration = null)
    {
        if (Status == ShowtimeSeatStatus.Sold)
            throw new DomainException("SEAT_ALREADY_SOLD", "Seat has already been sold.");

        if (Status == ShowtimeSeatStatus.Held &&
            HoldExpiresAt.HasValue &&
            HoldExpiresAt.Value > utcNow &&
            HeldByUserId != userId)
        {
            throw new DomainException("SEAT_ALREADY_HELD", "Seat is currently held by another customer.");
        }

        var duration = holdDuration ?? DefaultHoldDuration;
        if (duration <= TimeSpan.Zero)
            throw new DomainException("HOLD_DURATION_INVALID", "Hold duration must be positive.");

        Status = ShowtimeSeatStatus.Held;
        HeldByUserId = userId;
        HoldExpiresAt = utcNow.Add(duration);
        HoldExtended = false;
        BookingId = null;
        Touch(utcNow);
    }

    public void ExtendHoldOnce(Guid userId, DateTimeOffset utcNow, TimeSpan extraDuration)
    {
        if (Status != ShowtimeSeatStatus.Held || HeldByUserId != userId || !HoldExpiresAt.HasValue || HoldExpiresAt.Value <= utcNow)
            throw new DomainException("SEAT_HOLD_EXPIRED_OR_INVALID", "Phiên giữ ghế đã hết hạn hoặc không thuộc về bạn.");
        if (HoldExtended)
            throw new DomainException("HOLD_ALREADY_EXTENDED", "Bạn chỉ có thể gia hạn giữ ghế tối đa 1 lần cho mỗi phiên đặt vé.");
        if (extraDuration <= TimeSpan.Zero)
            throw new DomainException("HOLD_DURATION_INVALID", "Thời gian gia hạn phải lớn hơn 0.");

        HoldExpiresAt = HoldExpiresAt.Value.Add(extraDuration);
        HoldExtended = true;
        Touch(utcNow);
    }

    public void Release(Guid userId, DateTimeOffset utcNow)
    {
        if (Status == ShowtimeSeatStatus.Sold)
            throw new DomainException("SEAT_ALREADY_SOLD", "Cannot release a sold seat.");

        if (Status == ShowtimeSeatStatus.Held &&
            HoldExpiresAt.HasValue &&
            HoldExpiresAt.Value > utcNow &&
            HeldByUserId != userId)
        {
            throw new DomainException("SEAT_HELD_BY_ANOTHER_USER", "You cannot release a seat held by another user.");
        }

        ResetToAvailable(utcNow);
    }

    public bool ReleaseIfExpired(DateTimeOffset utcNow)
    {
        if (Status == ShowtimeSeatStatus.Held && HoldExpiresAt.HasValue && HoldExpiresAt.Value <= utcNow)
        {
            ResetToAvailable(utcNow);
            return true;
        }

        return false;
    }

    public void AttachToBooking(Guid bookingId, Guid userId, DateTimeOffset utcNow)
    {
        if (Status != ShowtimeSeatStatus.Held || HeldByUserId != userId || !HoldExpiresAt.HasValue || HoldExpiresAt.Value <= utcNow)
            throw new DomainException("SEAT_HOLD_EXPIRED_OR_INVALID", "Seat hold has expired or belongs to another customer.");

        BookingId = bookingId;
        Touch(utcNow);
    }

    public void MarkSold(Guid bookingId, Guid userId, DateTimeOffset utcNow)
    {
        if (Status == ShowtimeSeatStatus.Sold)
            throw new DomainException("SEAT_ALREADY_SOLD", "Seat has already been sold.");

        if (Status != ShowtimeSeatStatus.Held || HeldByUserId != userId)
            throw new DomainException("SEAT_NOT_HELD_BY_USER", "Seat must be held by the booking owner before marking as sold.");

        Status = ShowtimeSeatStatus.Sold;
        BookingId = bookingId;
        HoldExpiresAt = null;
        Touch(utcNow);
    }

    public void ReleaseFromBooking(DateTimeOffset utcNow)
    {
        ResetToAvailable(utcNow);
    }

    private void ResetToAvailable(DateTimeOffset utcNow)
    {
        Status = ShowtimeSeatStatus.Available;
        HeldByUserId = null;
        HoldExpiresAt = null;
        HoldExtended = false;
        BookingId = null;
        Touch(utcNow);
    }
}
