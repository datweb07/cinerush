using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class CancellationPolicyTier : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public double MinHoursBeforeShowtime { get; private set; }
    public decimal RefundPercentage { get; private set; }
    public bool AllowCancellation { get; private set; } = true;
    public string Description { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    private CancellationPolicyTier() { }

    public CancellationPolicyTier(
        string name,
        double minHoursBeforeShowtime,
        decimal refundPercentage,
        bool allowCancellation,
        string description,
        bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("POLICY_NAME_REQUIRED", "Tên bậc chính sách không được để trống.");
        if (minHoursBeforeShowtime < 0)
            throw new DomainException("POLICY_HOURS_INVALID", "Số giờ tối thiểu không được âm.");
        if (refundPercentage < 0 || refundPercentage > 100)
            throw new DomainException("POLICY_PERCENT_INVALID", "Tỉ lệ hoàn tiền phải từ 0% đến 100%.");

        Name = name.Trim();
        MinHoursBeforeShowtime = minHoursBeforeShowtime;
        RefundPercentage = allowCancellation ? refundPercentage : 0m;
        AllowCancellation = allowCancellation;
        Description = (description ?? string.Empty).Trim();
        IsActive = isActive;
    }

    public decimal CalculateRefundAmount(decimal totalPaidAmount)
    {
        if (!AllowCancellation || RefundPercentage <= 0)
            return 0m;

        return Math.Round(totalPaidAmount * (RefundPercentage / 100m), 0, MidpointRounding.AwayFromZero);
    }
}
