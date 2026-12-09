using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.Domain.Services;

public sealed record SeatPriceBreakdownItem(
    string SeatCode,
    SeatType SeatType,
    string TicketCategoryCode,
    decimal BasePrice,
    decimal SeatSurchargeAmount,
    decimal PricingRuleAdjustment,
    decimal CategoryDiscountAmount,
    decimal FinalPrice,
    bool RequiresIdCheck);

public sealed record CancellationEvaluationResult(
    bool Allowed,
    decimal RefundPercentage,
    decimal RefundAmount,
    string TierName,
    string PolicyMessage);

/// <summary>
/// Pure domain pricing and cancellation-tier evaluator.
/// Guarantees deterministic priority ordering and reproduces default VIP x1.25 / Couple x2.10 when no custom rules override.
/// </summary>
public static class PricingEngine
{
    public static decimal CalculateSeatPrice(
        decimal showtimeBasePrice,
        SeatType seatType,
        string? experience,
        DateTimeOffset localStartsAt,
        Guid? cinemaId,
        IReadOnlyCollection<SeatSurchargeRule>? surchargeRules = null,
        IReadOnlyCollection<PricingRule>? pricingRules = null,
        TicketCategory? ticketCategory = null)
    {
        var breakdown = CalculateSeatBreakdown(
            string.Empty,
            showtimeBasePrice,
            seatType,
            experience,
            localStartsAt,
            cinemaId,
            surchargeRules,
            pricingRules,
            ticketCategory);
        return breakdown.FinalPrice;
    }

    public static SeatPriceBreakdownItem CalculateSeatBreakdown(
        string seatCode,
        decimal showtimeBasePrice,
        SeatType seatType,
        string? experience,
        DateTimeOffset localStartsAt,
        Guid? cinemaId,
        IReadOnlyCollection<SeatSurchargeRule>? surchargeRules = null,
        IReadOnlyCollection<PricingRule>? pricingRules = null,
        TicketCategory? ticketCategory = null)
    {
        var categoryCode = ticketCategory?.Code ?? "ADULT";

        // 1. Apply highest-priority matching PricingRule (supports flat-rate day override)
        var afterRule = showtimeBasePrice;
        if (pricingRules is { Count: > 0 })
        {
            var matchedRule = pricingRules
                .Where(r => r.AppliesTo(localStartsAt, cinemaId, experience, categoryCode))
                .OrderByDescending(r => r.Priority)
                .ThenBy(r => r.CreatedAt)
                .FirstOrDefault();

            if (matchedRule is not null)
            {
                afterRule = matchedRule.CalculateAdjustedPrice(showtimeBasePrice);
            }
        }
        var ruleAdjustment = afterRule - showtimeBasePrice;

        // 2. Apply seat & format surcharge rules (fallback to standard VIP x1.25, Couple x2.10)
        decimal afterSurcharge;
        var matchedSeatRule = surchargeRules?
            .Where(r => r.Matches(seatType, experience))
            .OrderByDescending(r => r.Priority)
            .ThenByDescending(r => r.SeatType.HasValue ? 1 : 0)
            .ThenByDescending(r => !string.IsNullOrWhiteSpace(r.Experience) ? 1 : 0)
            .FirstOrDefault();

        if (matchedSeatRule is not null)
        {
            afterSurcharge = Math.Max(
                0m,
                Math.Round(afterRule * matchedSeatRule.Multiplier + matchedSeatRule.FlatSurcharge, 0, MidpointRounding.AwayFromZero));
        }
        else
        {
            afterSurcharge = seatType switch
            {
                SeatType.Vip => Math.Round(afterRule * 1.25m, 0, MidpointRounding.AwayFromZero),
                SeatType.Couple => Math.Round(afterRule * 2.10m, 0, MidpointRounding.AwayFromZero),
                _ => afterRule
            };
        }
        var seatSurchargeAmount = afterSurcharge - afterRule;

        // 3. Apply TicketCategory discount
        var finalPrice = ticketCategory is not null
            ? ticketCategory.ApplyDiscount(afterSurcharge)
            : afterSurcharge;
        var categoryDiscount = afterSurcharge - finalPrice;

        return new SeatPriceBreakdownItem(
            seatCode,
            seatType,
            categoryCode,
            showtimeBasePrice,
            seatSurchargeAmount,
            ruleAdjustment,
            categoryDiscount,
            finalPrice,
            ticketCategory?.RequiresIdCheck ?? false);
    }

    public static CancellationEvaluationResult EvaluateCancellationTier(
        DateTimeOffset utcNow,
        DateTimeOffset showtimeStartsAt,
        decimal totalPaidAmount,
        IReadOnlyCollection<CancellationPolicyTier> tiers)
    {
        var hoursRemaining = (showtimeStartsAt - utcNow).TotalHours;
        var activeTiers = tiers
            .Where(t => t.IsActive)
            .OrderByDescending(t => t.MinHoursBeforeShowtime)
            .ToArray();

        if (activeTiers.Length == 0)
        {
            // Fallback to legacy 2h flat policy
            if (hoursRemaining < 2.0)
            {
                return new CancellationEvaluationResult(
                    false, 0m, 0m, "Không hỗ trợ huỷ",
                    "Không thể huỷ vé trong vòng 2 giờ trước giờ chiếu.");
            }
            return new CancellationEvaluationResult(
                true, 100m, totalPaidAmount, "Hoàn 100%",
                "Hoàn 100% giá trị đơn vé trước giờ chiếu ít nhất 2 giờ.");
        }

        var matched = activeTiers.FirstOrDefault(t => hoursRemaining >= t.MinHoursBeforeShowtime)
                      ?? activeTiers[^1];

        if (!matched.AllowCancellation)
        {
            return new CancellationEvaluationResult(
                false, 0m, 0m, matched.Name,
                string.IsNullOrWhiteSpace(matched.Description)
                    ? "Chính sách hiện tại không hỗ trợ huỷ vé ở khung thời gian này."
                    : matched.Description);
        }

        var refund = matched.CalculateRefundAmount(totalPaidAmount);
        return new CancellationEvaluationResult(
            true,
            matched.RefundPercentage,
            refund,
            matched.Name,
            matched.Description);
    }
}
