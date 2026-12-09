using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class MembershipTier : BaseEntity
{
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public int MinPoints { get; private set; }
    public decimal EarnMultiplier { get; private set; } = 1m;
    public decimal DiscountPercent { get; private set; }
    public string BadgeColor { get; private set; } = "#6c757d";
    public int SortOrder { get; private set; }
    public decimal MinAnnualSpendVnd { get; private set; }

    private MembershipTier() { }

    public MembershipTier(
        string code,
        string name,
        int minPoints,
        decimal earnMultiplier,
        decimal discountPercent,
        string badgeColor,
        int sortOrder,
        decimal minAnnualSpendVnd = 0m)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainException("TIER_CODE_REQUIRED", "Membership tier code is required.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("TIER_NAME_REQUIRED", "Membership tier name is required.");
        if (minPoints < 0)
            throw new DomainException("TIER_MIN_POINTS_INVALID", "Minimum points cannot be negative.");
        if (earnMultiplier <= 0)
            throw new DomainException("TIER_MULTIPLIER_INVALID", "Earn multiplier must be positive.");

        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        MinPoints = minPoints;
        EarnMultiplier = earnMultiplier;
        DiscountPercent = Math.Clamp(discountPercent, 0, 50);
        BadgeColor = string.IsNullOrWhiteSpace(badgeColor) ? "#6c757d" : badgeColor.Trim();
        SortOrder = sortOrder;
        MinAnnualSpendVnd = Math.Max(0m, minAnnualSpendVnd);
    }
}
