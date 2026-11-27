using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class Voucher : BaseEntity
{
    public string Code { get; private set; } = string.Empty;
    public DiscountType DiscountType { get; private set; }
    public decimal DiscountValue { get; private set; }
    public decimal MinOrderAmount { get; private set; }
    public decimal? MaxDiscountAmount { get; private set; }
    public int UsageLimit { get; private set; }
    public int UsedCount { get; private set; }
    public DateTimeOffset ValidFrom { get; private set; }
    public DateTimeOffset ValidTo { get; private set; }
    public bool IsActive { get; private set; } = true;

    public ICollection<Booking> Bookings { get; private set; } = new List<Booking>();

    private Voucher() { }

    public Voucher(
        string code,
        DiscountType discountType,
        decimal discountValue,
        decimal minOrderAmount,
        decimal? maxDiscountAmount,
        int usageLimit,
        DateTimeOffset validFrom,
        DateTimeOffset validTo,
        bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainException("VOUCHER_CODE_REQUIRED", "Voucher code is required.");
        if (discountValue <= 0)
            throw new DomainException("VOUCHER_VALUE_INVALID", "Discount value must be greater than zero.");
        if (discountType == DiscountType.Percentage && discountValue > 100)
            throw new DomainException("VOUCHER_PERCENT_INVALID", "Percentage discount cannot exceed 100%.");
        if (validTo <= validFrom)
            throw new DomainException("VOUCHER_PERIOD_INVALID", "Voucher end date must be after start date.");

        Code = code.Trim().ToUpperInvariant();
        DiscountType = discountType;
        DiscountValue = discountValue;
        MinOrderAmount = Math.Max(0, minOrderAmount);
        MaxDiscountAmount = maxDiscountAmount;
        UsageLimit = Math.Max(0, usageLimit);
        ValidFrom = validFrom;
        ValidTo = validTo;
        IsActive = isActive;
    }

    public decimal CalculateDiscount(decimal subtotal, DateTimeOffset utcNow)
    {
        ValidateUsable(subtotal, utcNow);

        var rawDiscount = DiscountType == DiscountType.Percentage
            ? Math.Round(subtotal * (DiscountValue / 100m), 2, MidpointRounding.AwayFromZero)
            : DiscountValue;

        if (MaxDiscountAmount.HasValue && rawDiscount > MaxDiscountAmount.Value)
            rawDiscount = MaxDiscountAmount.Value;

        return Math.Min(rawDiscount, subtotal);
    }

    public void Redeem(decimal subtotal, DateTimeOffset utcNow)
    {
        ValidateUsable(subtotal, utcNow);
        UsedCount++;
        Touch(utcNow);
    }

    private void ValidateUsable(decimal subtotal, DateTimeOffset utcNow)
    {
        if (!IsActive)
            throw new DomainException("VOUCHER_INACTIVE", "Voucher is no longer active.");
        if (utcNow < ValidFrom || utcNow > ValidTo)
            throw new DomainException("VOUCHER_EXPIRED", "Voucher is not valid at this time.");
        if (UsageLimit > 0 && UsedCount >= UsageLimit)
            throw new DomainException("VOUCHER_LIMIT_REACHED", "Voucher usage limit has been reached.");
        if (subtotal < MinOrderAmount)
            throw new DomainException("VOUCHER_MIN_ORDER_NOT_MET", $"Minimum order amount for this voucher is {MinOrderAmount:N0}.");
    }
}
