using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class PricingRule : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public bool WeekendOnly { get; private set; }
    public int? StartHour { get; private set; }
    public int? EndHour { get; private set; }
    public decimal Multiplier { get; private set; } = 1.0m;
    public decimal FlatAdjustment { get; private set; }
    public int Priority { get; private set; }
    public bool IsActive { get; private set; } = true;

    private PricingRule() { }

    public PricingRule(
        string name,
        bool weekendOnly,
        int? startHour,
        int? endHour,
        decimal multiplier,
        decimal flatAdjustment,
        int priority = 0,
        bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("PRICING_RULE_NAME_REQUIRED", "Tên quy tắc giá không được để trống.");
        if (multiplier <= 0 || multiplier > 5)
            throw new DomainException("PRICING_RULE_MULTIPLIER_INVALID", "Hệ số giá phải lớn hơn 0 và không quá 5.");
        if (startHour.HasValue && (startHour < 0 || startHour > 23))
            throw new DomainException("PRICING_RULE_HOUR_INVALID", "Giờ bắt đầu phải trong khoảng 0-23.");
        if (endHour.HasValue && (endHour < 0 || endHour > 23))
            throw new DomainException("PRICING_RULE_HOUR_INVALID", "Giờ kết thúc phải trong khoảng 0-23.");

        Name = name.Trim();
        WeekendOnly = weekendOnly;
        StartHour = startHour;
        EndHour = endHour;
        Multiplier = multiplier;
        FlatAdjustment = flatAdjustment;
        Priority = priority;
        IsActive = isActive;
    }

    public bool AppliesTo(DateTimeOffset localStartsAt)
    {
        if (!IsActive)
            return false;

        if (WeekendOnly && localStartsAt.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            return false;

        var hour = localStartsAt.Hour;
        if (StartHour.HasValue && hour < StartHour.Value)
            return false;
        if (EndHour.HasValue && hour > EndHour.Value)
            return false;

        return true;
    }

    public decimal CalculateAdjustedPrice(decimal basePrice)
    {
        var computed = Math.Round((basePrice * Multiplier) + FlatAdjustment, 0, MidpointRounding.AwayFromZero);
        return Math.Max(0m, computed);
    }

    public void SetActive(bool isActive, DateTimeOffset utcNow)
    {
        IsActive = isActive;
        Touch(utcNow);
    }
}
