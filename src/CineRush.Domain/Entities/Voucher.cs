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

    // Additive Phase 6 conditional targeting & stacking rules
    public Guid? MovieId { get; private set; }
    public Guid? CinemaId { get; private set; }
    public string? Experience { get; private set; }
    public string? TicketCategoryCode { get; private set; }
    public int? MaxUsesPerUser { get; private set; }
    public bool StackableWithPoints { get; private set; } = true;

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

    public void ConfigureConditions(
        Guid? movieId = null,
        Guid? cinemaId = null,
        string? experience = null,
        string? ticketCategoryCode = null,
        int? maxUsesPerUser = null,
        bool stackableWithPoints = true)
    {
        MovieId = movieId;
        CinemaId = cinemaId;
        Experience = string.IsNullOrWhiteSpace(experience) ? null : experience.Trim();
        TicketCategoryCode = string.IsNullOrWhiteSpace(ticketCategoryCode) ? null : ticketCategoryCode.Trim().ToUpperInvariant();
        MaxUsesPerUser = maxUsesPerUser;
        StackableWithPoints = stackableWithPoints;
    }

    public (bool IsEligible, decimal DiscountAmount, string? Reason) EvaluateEligibility(
        decimal subtotal,
        DateTimeOffset utcNow,
        Guid? movieId = null,
        Guid? cinemaId = null,
        string? experience = null,
        string? ticketCategoryCode = null,
        int userUsedCount = 0)
    {
        if (!IsActive)
            return (false, 0m, "Mã ưu đãi đã ngừng hoạt động.");
        if (utcNow < ValidFrom || utcNow > ValidTo)
            return (false, 0m, "Mã ưu đãi đã hết hạn hoặc chưa đến thời gian áp dụng.");
        if (UsageLimit > 0 && UsedCount >= UsageLimit)
            return (false, 0m, "Mã ưu đãi đã hết lượt sử dụng.");
        if (MaxUsesPerUser.HasValue && userUsedCount >= MaxUsesPerUser.Value)
            return (false, 0m, $"Bạn đã sử dụng hết lượt cho mã này (tối đa {MaxUsesPerUser.Value} lần/tài khoản).");
        if (MovieId.HasValue && (!movieId.HasValue || MovieId.Value != movieId.Value))
            return (false, 0m, "Mã ưu đãi không áp dụng cho bộ phim này.");
        if (CinemaId.HasValue && (!cinemaId.HasValue || CinemaId.Value != cinemaId.Value))
            return (false, 0m, "Mã ưu đãi không áp dụng cho rạp chiếu này.");
        if (!string.IsNullOrWhiteSpace(Experience) &&
            !string.Equals(Experience, experience, StringComparison.OrdinalIgnoreCase))
            return (false, 0m, $"Mã ưu đãi chỉ áp dụng cho định dạng {Experience}.");
        if (!string.IsNullOrWhiteSpace(TicketCategoryCode) &&
            !string.Equals(TicketCategoryCode, ticketCategoryCode, StringComparison.OrdinalIgnoreCase))
            return (false, 0m, $"Mã ưu đãi chỉ áp dụng cho loại vé {TicketCategoryCode}.");
        if (subtotal < MinOrderAmount)
            return (false, 0m, $"Đơn hàng tối thiểu {MinOrderAmount:N0} đ để sử dụng mã này.");

        var rawDiscount = DiscountType == DiscountType.Percentage
            ? Math.Round(subtotal * (DiscountValue / 100m), 2, MidpointRounding.AwayFromZero)
            : DiscountValue;

        if (MaxDiscountAmount.HasValue && rawDiscount > MaxDiscountAmount.Value)
            rawDiscount = MaxDiscountAmount.Value;

        return (true, Math.Min(rawDiscount, subtotal), null);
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
