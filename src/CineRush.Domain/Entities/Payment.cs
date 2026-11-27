using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class Payment : BaseEntity
{
    public Guid BookingId { get; private set; }
    public Booking Booking { get; private set; } = null!;

    public string Provider { get; private set; } = "MockGateway";
    public string ProviderTxId { get; private set; } = string.Empty;
    public PaymentStatus Status { get; private set; } = PaymentStatus.Pending;
    public decimal Amount { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }
    public DateTimeOffset? RefundedAt { get; private set; }

    private Payment() { }

    public Payment(Guid bookingId, string provider, string providerTxId, decimal amount)
    {
        if (string.IsNullOrWhiteSpace(provider))
            throw new DomainException("PAYMENT_PROVIDER_REQUIRED", "Payment provider is required.");
        if (string.IsNullOrWhiteSpace(providerTxId))
            throw new DomainException("PAYMENT_TX_REQUIRED", "Provider transaction ID is required.");
        if (amount < 0)
            throw new DomainException("PAYMENT_AMOUNT_INVALID", "Payment amount cannot be negative.");

        BookingId = bookingId;
        Provider = provider.Trim();
        ProviderTxId = providerTxId.Trim();
        Amount = amount;
        Status = PaymentStatus.Pending;
    }

    public void MarkSucceeded(DateTimeOffset utcNow)
    {
        if (Status == PaymentStatus.Succeeded)
            return;
        if (Status != PaymentStatus.Pending)
            throw new DomainException("PAYMENT_INVALID_TRANSITION", $"Cannot mark payment '{Status}' as succeeded.");

        Status = PaymentStatus.Succeeded;
        PaidAt = utcNow;
        Touch(utcNow);
    }

    public void MarkFailed(DateTimeOffset utcNow)
    {
        if (Status != PaymentStatus.Pending)
            throw new DomainException("PAYMENT_INVALID_TRANSITION", $"Cannot mark payment '{Status}' as failed.");

        Status = PaymentStatus.Failed;
        Touch(utcNow);
    }

    public void MarkRefunded(DateTimeOffset utcNow)
    {
        if (Status != PaymentStatus.Succeeded)
            throw new DomainException("PAYMENT_CANNOT_REFUND", "Only succeeded payments can be refunded.");

        Status = PaymentStatus.Refunded;
        RefundedAt = utcNow;
        Touch(utcNow);
    }
}
