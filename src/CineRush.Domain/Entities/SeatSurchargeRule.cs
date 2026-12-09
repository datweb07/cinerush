using CineRush.Domain.Common;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Entities;

public class SeatSurchargeRule : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public SeatType? SeatType { get; private set; }
    public string? Experience { get; private set; }
    public decimal Multiplier { get; private set; } = 1.0m;
    public decimal FlatSurcharge { get; private set; }
    public int Priority { get; private set; }
    public bool IsActive { get; private set; } = true;

    private SeatSurchargeRule() { }

    public SeatSurchargeRule(
        string name,
        SeatType? seatType,
        string? experience,
        decimal multiplier,
        decimal flatSurcharge = 0m,
        int priority = 0,
        bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("SURCHARGE_NAME_REQUIRED", "Tên phụ thu không được để trống.");
        if (multiplier <= 0 || multiplier > 5)
            throw new DomainException("SURCHARGE_MULTIPLIER_INVALID", "Hệ số phụ thu phải lớn hơn 0 và không quá 5.");

        Name = name.Trim();
        SeatType = seatType;
        Experience = string.IsNullOrWhiteSpace(experience) ? null : experience.Trim();
        Multiplier = multiplier;
        FlatSurcharge = flatSurcharge;
        Priority = priority;
        IsActive = isActive;
    }

    public bool Matches(SeatType seatType, string? experience)
    {
        if (!IsActive) return false;
        if (SeatType.HasValue && SeatType.Value != seatType) return false;
        if (!string.IsNullOrWhiteSpace(Experience) &&
            !string.Equals(Experience, experience, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    public void SetActive(bool isActive, DateTimeOffset utcNow)
    {
        IsActive = isActive;
        Touch(utcNow);
    }
}
