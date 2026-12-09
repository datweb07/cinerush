using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class Booking : BaseEntity
{
    public static readonly TimeSpan DefaultCancellationNotice = TimeSpan.FromHours(2);

    public string BookingCode { get; private set; } = string.Empty;
    public Guid UserId { get; private set; }

    public Guid ShowtimeId { get; private set; }
    public Showtime Showtime { get; private set; } = null!;

    public Guid? VoucherId { get; private set; }
    public Voucher? Voucher { get; private set; }

    public BookingStatus Status { get; private set; } = BookingStatus.Pending;
    public decimal SubtotalAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal TotalAmount { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }

    // Additive Phase 5 snapshot & tiered refund metadata
    public string? PriceBreakdownJson { get; private set; }
    public decimal? RefundAmount { get; private set; }
    public string? CancellationReason { get; private set; }

    public ICollection<ShowtimeSeat> ShowtimeSeats { get; private set; } = new List<ShowtimeSeat>();
    public ICollection<OrderFoodItem> FoodItems { get; private set; } = new List<OrderFoodItem>();
    public ICollection<Payment> Payments { get; private set; } = new List<Payment>();
    public ICollection<Ticket> Tickets { get; private set; } = new List<Ticket>();

    private Booking() { }

    public Booking(
        string bookingCode,
        Guid userId,
        Guid showtimeId,
        decimal subtotalAmount,
        decimal discountAmount,
        DateTimeOffset expiresAt,
        Guid? voucherId = null)
    {
        if (string.IsNullOrWhiteSpace(bookingCode))
            throw new DomainException("BOOKING_CODE_REQUIRED", "Booking code is required.");
        if (subtotalAmount < 0 || discountAmount < 0)
            throw new DomainException("BOOKING_AMOUNT_INVALID", "Amounts cannot be negative.");
        if (discountAmount > subtotalAmount)
            throw new DomainException("BOOKING_DISCOUNT_EXCEEDS_SUBTOTAL", "Discount cannot exceed subtotal.");

        BookingCode = bookingCode.Trim().ToUpperInvariant();
        UserId = userId;
        ShowtimeId = showtimeId;
        VoucherId = voucherId;
        SubtotalAmount = subtotalAmount;
        DiscountAmount = discountAmount;
        TotalAmount = subtotalAmount - discountAmount;
        ExpiresAt = expiresAt;
        Status = BookingStatus.Pending;
    }

    public void Confirm(DateTimeOffset utcNow)
    {
        if (Status == BookingStatus.Confirmed)
            return;
        if (Status != BookingStatus.Pending)
            throw new DomainException("BOOKING_CANNOT_CONFIRM", $"Cannot confirm booking in status '{Status}'.");
        if (utcNow > ExpiresAt)
            throw new DomainException("BOOKING_EXPIRED", "Booking hold has expired.");

        Status = BookingStatus.Confirmed;
        ConfirmedAt = utcNow;
        Touch(utcNow);
    }

    public void Cancel(DateTimeOffset utcNow, DateTimeOffset showtimeStartsAt, TimeSpan? minimumNotice = null)
    {
        if (Status is BookingStatus.Cancelled or BookingStatus.Expired)
            throw new DomainException("BOOKING_ALREADY_CLOSED", $"Booking is already '{Status}'.");

        var notice = minimumNotice ?? DefaultCancellationNotice;
        if (Status == BookingStatus.Confirmed && showtimeStartsAt - utcNow < notice)
            throw new DomainException("CANCELLATION_WINDOW_CLOSED", $"Confirmed bookings can only be cancelled at least {notice.TotalHours:0.#} hours before showtime.");

        Status = BookingStatus.Cancelled;
        CancelledAt = utcNow;
        Touch(utcNow);
    }

    public void AttachPriceBreakdown(string breakdownJson, DateTimeOffset utcNow)
    {
        PriceBreakdownJson = breakdownJson;
        Touch(utcNow);
    }

    public void CancelWithRefund(DateTimeOffset utcNow, decimal refundAmount, string? reason)
    {
        if (Status is BookingStatus.Cancelled or BookingStatus.Expired)
            throw new DomainException("BOOKING_ALREADY_CLOSED", $"Booking is already '{Status}'.");

        Status = BookingStatus.Cancelled;
        CancelledAt = utcNow;
        RefundAmount = Math.Max(0m, Math.Min(TotalAmount, refundAmount));
        CancellationReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Touch(utcNow);
    }

    public void Expire(DateTimeOffset utcNow)
    {
        if (Status != BookingStatus.Pending)
            throw new DomainException("BOOKING_CANNOT_EXPIRE", $"Only pending bookings can expire (current: '{Status}').");

        Status = BookingStatus.Expired;
        Touch(utcNow);
    }
}
