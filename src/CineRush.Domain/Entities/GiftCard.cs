using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class GiftCard : BaseEntity
{
    public string Code { get; private set; } = string.Empty;
    public decimal InitialBalance { get; private set; }
    public decimal RemainingBalance { get; private set; }
    public Guid? PurchasedByUserId { get; private set; }
    public string? RecipientEmail { get; private set; }
    public string? RecipientName { get; private set; }
    public string? Message { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public bool IsActive { get; private set; } = true;
    public Guid? RedeemedByUserId { get; private set; }
    public DateTimeOffset? RedeemedAt { get; private set; }

    private GiftCard() { }

    public GiftCard(
        string code,
        decimal initialBalance,
        DateTimeOffset expiresAt,
        Guid? purchasedByUserId = null,
        string? recipientEmail = null,
        string? recipientName = null,
        string? message = null)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainException("GIFTCARD_CODE_REQUIRED", "Mã thẻ quà tặng không được để trống.");
        if (initialBalance <= 0)
            throw new DomainException("GIFTCARD_AMOUNT_INVALID", "Mệnh giá thẻ quà tặng phải lớn hơn 0.");

        Code = code.Trim().ToUpperInvariant();
        InitialBalance = initialBalance;
        RemainingBalance = initialBalance;
        ExpiresAt = expiresAt;
        PurchasedByUserId = purchasedByUserId;
        RecipientEmail = string.IsNullOrWhiteSpace(recipientEmail) ? null : recipientEmail.Trim();
        RecipientName = string.IsNullOrWhiteSpace(recipientName) ? null : recipientName.Trim();
        Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        IsActive = true;
    }

    public decimal RedeemFullToWallet(Guid userId, DateTimeOffset utcNow)
    {
        if (!IsActive)
            throw new DomainException("GIFTCARD_INACTIVE", "Thẻ quà tặng đã ngừng hoạt động.");
        if (utcNow > ExpiresAt)
            throw new DomainException("GIFTCARD_EXPIRED", "Thẻ quà tặng đã hết hạn sử dụng.");
        if (RemainingBalance <= 0)
            throw new DomainException("GIFTCARD_EMPTY", "Thẻ quà tặng này đã được sử dụng hết số dư.");

        var amount = RemainingBalance;
        RemainingBalance = 0m;
        RedeemedByUserId = userId;
        RedeemedAt = utcNow;
        Touch(utcNow);
        return amount;
    }
}
