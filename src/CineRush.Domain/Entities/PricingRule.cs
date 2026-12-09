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

    // Additive Phase 5 extensions (all nullable so existing rules remain 100% compatible)
    /// <summary>Bitmask of DayOfWeek (Sun=1, Mon=2, Tue=4, Wed=8, Thu=16, Fri=32, Sat=64).</summary>
    public int? DaysOfWeekMask { get; private set; }
    public DateOnly? ValidFrom { get; private set; }
    public DateOnly? ValidTo { get; private set; }
    public Guid? CinemaId { get; private set; }
    public string? Experience { get; private set; }
    public string? TicketCategoryCode { get; private set; }
    /// <summary>When set, overrides the base price with a flat rate (e.g. "Ngày đồng giá 55.000đ").</summary>
    public decimal? FlatOverridePrice { get; private set; }

    private PricingRule() { }

    public PricingRule(
        string name,
        bool weekendOnly,
        int? startHour,
        int? endHour,
        decimal multiplier,
        decimal flatAdjustment,
        int priority = 0,
        bool isActive = true,
        int? daysOfWeekMask = null,
        DateOnly? validFrom = null,
        DateOnly? validTo = null,
        Guid? cinemaId = null,
        string? experience = null,
        string? ticketCategoryCode = null,
        decimal? flatOverridePrice = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("PRICING_RULE_NAME_REQUIRED", "Tên quy tắc giá không được để trống.");
        if (multiplier <= 0 || multiplier > 5)
            throw new DomainException("PRICING_RULE_MULTIPLIER_INVALID", "Hệ số giá phải lớn hơn 0 và không quá 5.");
        if (startHour.HasValue && (startHour < 0 || startHour > 23))
            throw new DomainException("PRICING_RULE_HOUR_INVALID", "Giờ bắt đầu phải trong khoảng 0-23.");
        if (endHour.HasValue && (endHour < 0 || endHour > 23))
            throw new DomainException("PRICING_RULE_HOUR_INVALID", "Giờ kết thúc phải trong khoảng 0-23.");
        if (flatOverridePrice.HasValue && flatOverridePrice.Value < 0)
            throw new DomainException("PRICING_RULE_PRICE_INVALID", "Giá đồng giá không được âm.");
        if (validFrom.HasValue && validTo.HasValue && validTo.Value < validFrom.Value)
            throw new DomainException("PRICING_RULE_DATE_INVALID", "Ngày kết thúc phải sau hoặc bằng ngày bắt đầu.");

        Name = name.Trim();
        WeekendOnly = weekendOnly;
        StartHour = startHour;
        EndHour = endHour;
        Multiplier = multiplier;
        FlatAdjustment = flatAdjustment;
        Priority = priority;
        IsActive = isActive;
        DaysOfWeekMask = daysOfWeekMask;
        ValidFrom = validFrom;
        ValidTo = validTo;
        CinemaId = cinemaId;
        Experience = string.IsNullOrWhiteSpace(experience) ? null : experience.Trim();
        TicketCategoryCode = string.IsNullOrWhiteSpace(ticketCategoryCode) ? null : ticketCategoryCode.Trim().ToUpperInvariant();
        FlatOverridePrice = flatOverridePrice;
    }

    public bool AppliesTo(DateTimeOffset localStartsAt) =>
        AppliesTo(localStartsAt, null, null, null);

    public bool AppliesTo(
        DateTimeOffset localStartsAt,
        Guid? cinemaId,
        string? experience,
        string? ticketCategoryCode)
    {
        if (!IsActive)
            return false;

        if (WeekendOnly && localStartsAt.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            return false;

        if (DaysOfWeekMask.HasValue)
        {
            var bit = 1 << (int)localStartsAt.DayOfWeek;
            if ((DaysOfWeekMask.Value & bit) == 0)
                return false;
        }

        var localDate = DateOnly.FromDateTime(localStartsAt.Date);
        if (ValidFrom.HasValue && localDate < ValidFrom.Value)
            return false;
        if (ValidTo.HasValue && localDate > ValidTo.Value)
            return false;

        var hour = localStartsAt.Hour;
        if (StartHour.HasValue && hour < StartHour.Value)
            return false;
        if (EndHour.HasValue && hour > EndHour.Value)
            return false;

        if (CinemaId.HasValue && cinemaId.HasValue && CinemaId.Value != cinemaId.Value)
            return false;
        if (!string.IsNullOrWhiteSpace(Experience) &&
            !string.Equals(Experience, experience, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(TicketCategoryCode) &&
            !string.Equals(TicketCategoryCode, ticketCategoryCode, StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    public decimal CalculateAdjustedPrice(decimal basePrice)
    {
        if (FlatOverridePrice.HasValue)
            return Math.Max(0m, Math.Round(FlatOverridePrice.Value, 0, MidpointRounding.AwayFromZero));

        var computed = Math.Round((basePrice * Multiplier) + FlatAdjustment, 0, MidpointRounding.AwayFromZero);
        return Math.Max(0m, computed);
    }

    public void SetActive(bool isActive, DateTimeOffset utcNow)
    {
        IsActive = isActive;
        Touch(utcNow);
    }
}
