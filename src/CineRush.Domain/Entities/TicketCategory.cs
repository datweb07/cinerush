using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class TicketCategory : BaseEntity
{
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;

    /// <summary>
    /// DiscountType.Percentage or DiscountType.FixedAmount; DiscountValue == 0 means full price.
    /// </summary>
    public DiscountType DiscountType { get; private set; } = DiscountType.Percentage;
    public decimal DiscountValue { get; private set; }

    public bool OnlineEnabled { get; private set; } = true;
    public bool PosEnabled { get; private set; } = true;
    public bool RequiresIdCheck { get; private set; }
    public int? MinAge { get; private set; }
    public int? MaxAge { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;

    private TicketCategory() { }

    public TicketCategory(
        string code,
        string name,
        string description,
        DiscountType discountType,
        decimal discountValue,
        bool onlineEnabled,
        bool posEnabled,
        bool requiresIdCheck,
        int? minAge = null,
        int? maxAge = null,
        int sortOrder = 0,
        bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainException("TICKET_CATEGORY_CODE_REQUIRED", "Mã loại vé không được để trống.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("TICKET_CATEGORY_NAME_REQUIRED", "Tên loại vé không được để trống.");
        if (discountValue < 0)
            throw new DomainException("TICKET_CATEGORY_DISCOUNT_INVALID", "Mức giảm không hợp lệ.");
        if (discountType == DiscountType.Percentage && discountValue > 100)
            throw new DomainException("TICKET_CATEGORY_DISCOUNT_INVALID", "Phần trăm giảm không được vượt quá 100%.");

        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        Description = (description ?? string.Empty).Trim();
        DiscountType = discountType;
        DiscountValue = discountValue;
        OnlineEnabled = onlineEnabled;
        PosEnabled = posEnabled;
        RequiresIdCheck = requiresIdCheck;
        MinAge = minAge;
        MaxAge = maxAge;
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    public decimal ApplyDiscount(decimal baseSeatPrice)
    {
        if (DiscountValue <= 0)
            return baseSeatPrice;

        var discount = DiscountType == DiscountType.Percentage
            ? Math.Round(baseSeatPrice * (DiscountValue / 100m), 0, MidpointRounding.AwayFromZero)
            : DiscountValue;

        return Math.Max(0m, baseSeatPrice - discount);
    }

    public void Update(
        string name,
        string description,
        DiscountType discountType,
        decimal discountValue,
        bool onlineEnabled,
        bool posEnabled,
        bool requiresIdCheck,
        bool isActive,
        DateTimeOffset utcNow)
    {
        Name = name.Trim();
        Description = (description ?? string.Empty).Trim();
        DiscountType = discountType;
        DiscountValue = discountValue;
        OnlineEnabled = onlineEnabled;
        PosEnabled = posEnabled;
        RequiresIdCheck = requiresIdCheck;
        IsActive = isActive;
        Touch(utcNow);
    }
}
