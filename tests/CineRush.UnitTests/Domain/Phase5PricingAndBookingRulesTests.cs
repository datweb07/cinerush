using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Domain.Services;

namespace CineRush.UnitTests.Domain;

public sealed class Phase5PricingAndBookingRulesTests
{
    [Fact]
    public void PricingEngine_DefaultFallback_ReproducesVip125AndCouple210()
    {
        var now = new DateTimeOffset(2026, 12, 10, 14, 0, 0, TimeSpan.FromHours(7));
        Assert.Equal(100_000m, PricingEngine.CalculateSeatPrice(100_000m, SeatType.Standard, "Standard", now, null));
        Assert.Equal(125_000m, PricingEngine.CalculateSeatPrice(100_000m, SeatType.Vip, "Standard", now, null));
        Assert.Equal(210_000m, PricingEngine.CalculateSeatPrice(100_000m, SeatType.Couple, "Standard", now, null));
    }

    [Fact]
    public void PricingEngine_FlatRateDayRule_And_TicketCategoryDiscount_CalculateCorrectly()
    {
        // Wednesday (DayOfWeek.Wednesday = 3 -> bitmask 1 << 3 = 8)
        var wednesday = new DateTimeOffset(2026, 12, 9, 19, 0, 0, TimeSpan.FromHours(7));
        var flatDayRule = new PricingRule(
            name: "Thứ 4 Vui Vẻ đồng giá 65K",
            weekendOnly: false,
            startHour: null,
            endHour: null,
            multiplier: 1.0m,
            flatAdjustment: 0m,
            priority: 20,
            daysOfWeekMask: 1 << (int)DayOfWeek.Wednesday,
            flatOverridePrice: 65_000m);

        var studentCat = new TicketCategory(
            "STUDENT", "HSSV", "Ưu đãi HSSV",
            DiscountType.Percentage, 20m,
            onlineEnabled: false, posEnabled: true, requiresIdCheck: true);

        var breakdown = PricingEngine.CalculateSeatBreakdown(
            "C4",
            100_000m,
            SeatType.Standard,
            "Standard",
            wednesday,
            null,
            surchargeRules: null,
            pricingRules: [flatDayRule],
            ticketCategory: studentCat);

        Assert.Equal(-35_000m, breakdown.PricingRuleAdjustment);
        Assert.Equal(13_000m, breakdown.CategoryDiscountAmount);
        Assert.Equal(52_000m, breakdown.FinalPrice);
        Assert.True(breakdown.RequiresIdCheck);
    }

    [Fact]
    public void PricingEngine_FormatSurchargeRule_OverridesDefaultByPriority()
    {
        var now = new DateTimeOffset(2026, 12, 10, 20, 0, 0, TimeSpan.FromHours(7));
        var rules = new[]
        {
            new SeatSurchargeRule("VIP chuẩn", SeatType.Vip, null, 1.25m, 0m, priority: 10),
            new SeatSurchargeRule("VIP IMAX", SeatType.Vip, "IMAX", 1.30m, 20_000m, priority: 25)
        };

        var price = PricingEngine.CalculateSeatPrice(100_000m, SeatType.Vip, "IMAX", now, null, surchargeRules: rules);
        Assert.Equal(150_000m, price);
    }

    [Fact]
    public void BookingRulesEngine_OnlineSalesCutoff_BlocksWithinCutoffMinutes()
    {
        var now = DateTimeOffset.UtcNow;
        var ex = Assert.Throws<DomainException>(() =>
            BookingRulesEngine.ValidateOnlineSalesCutoff(now, now.AddMinutes(10), cutoffMinutes: 15));
        Assert.Equal("ONLINE_SALES_CLOSED", ex.ErrorCode);

        // 20 minutes left should pass
        BookingRulesEngine.ValidateOnlineSalesCutoff(now, now.AddMinutes(20), cutoffMinutes: 15);
    }

    [Fact]
    public void BookingRulesEngine_AgeRestriction_And_YouthCurfew_EnforcedWhenEnabled()
    {
        var showtime = new DateTimeOffset(2026, 12, 10, 22, 30, 0, TimeSpan.FromHours(7));

        // T18 without DOB -> AGE_DOB_REQUIRED
        var missingDob = Assert.Throws<DomainException>(() =>
            BookingRulesEngine.ValidateAgeRestriction("T18", null, showtime, enforceAgeRestriction: true, youthCurfewHour: 22));
        Assert.Equal("AGE_DOB_REQUIRED", missingDob.ErrorCode);

        // T18 with 16yo -> AGE_RESTRICTION_VIOLATION
        var underage = Assert.Throws<DomainException>(() =>
            BookingRulesEngine.ValidateAgeRestriction("T18", new DateOnly(2010, 1, 1), showtime, enforceAgeRestriction: true, youthCurfewHour: 22));
        Assert.Equal("AGE_RESTRICTION_VIOLATION", underage.ErrorCode);

        // P movie after 22:00 with 14yo -> YOUTH_LATE_CURFEW
        var curfew = Assert.Throws<DomainException>(() =>
            BookingRulesEngine.ValidateAgeRestriction("P", new DateOnly(2012, 5, 1), showtime, enforceAgeRestriction: true, youthCurfewHour: 22));
        Assert.Equal("YOUTH_LATE_CURFEW", curfew.ErrorCode);

        // T18 with 25yo -> passes
        BookingRulesEngine.ValidateAgeRestriction("T18", new DateOnly(2001, 3, 15), showtime, enforceAgeRestriction: true, youthCurfewHour: 22);
    }

    [Fact]
    public void BookingRulesEngine_NoOrphanSingleSeat_DetectsGapAndSuggestsAlternative()
    {
        var ids = Enumerable.Range(1, 6).Select(_ => Guid.NewGuid()).ToArray();
        var row = ids.Select((id, idx) => new SeatGridSlot(
            id, "C", idx + 1, $"C{idx + 1}", SeatType.Standard, false, IsAvailable: true)).ToArray();

        // Selecting C2 alone leaves C1 as an orphan single seat next to the wall
        var bad = BookingRulesEngine.ValidateNoOrphanSingleSeat(row, [ids[1]]);
        Assert.False(bad.IsValid);
        Assert.Equal("C1", bad.OrphanSeatCode);

        // Selecting C1 and C2 together leaves C3..C6 (4 seats) -> valid
        var ok = BookingRulesEngine.ValidateNoOrphanSingleSeat(row, [ids[0], ids[1]]);
        Assert.True(ok.IsValid);
    }

    [Fact]
    public void ShowtimeSeat_ExtendHoldOnce_SucceedsOnceAndRejectsSecondExtension()
    {
        var now = DateTimeOffset.UtcNow;
        var userId = Guid.NewGuid();
        var seat = new ShowtimeSeat(Guid.NewGuid(), Guid.NewGuid(), 100_000m);
        seat.Hold(userId, now, TimeSpan.FromMinutes(8));

        seat.ExtendHoldOnce(userId, now.AddMinutes(2), TimeSpan.FromMinutes(5));
        Assert.True(seat.HoldExtended);
        Assert.Equal(now.AddMinutes(13), seat.HoldExpiresAt);

        var ex = Assert.Throws<DomainException>(() =>
            seat.ExtendHoldOnce(userId, now.AddMinutes(3), TimeSpan.FromMinutes(5)));
        Assert.Equal("HOLD_ALREADY_EXTENDED", ex.ErrorCode);
    }

    [Fact]
    public void PricingEngine_EvaluateCancellationTier_SupportsTieredAndNonRefundable()
    {
        var now = DateTimeOffset.UtcNow;
        var tiers = new[]
        {
            new CancellationPolicyTier("Trước 24h", 24, 100m, true, "Hoàn 100%"),
            new CancellationPolicyTier("Từ 2-24h", 2, 50m, true, "Hoàn 50%"),
            new CancellationPolicyTier("Dưới 2h", 0, 0m, false, "Không hoàn")
        };

        var r100 = PricingEngine.EvaluateCancellationTier(now, now.AddHours(30), 200_000m, tiers);
        Assert.True(r100.Allowed);
        Assert.Equal(200_000m, r100.RefundAmount);

        var r50 = PricingEngine.EvaluateCancellationTier(now, now.AddHours(6), 200_000m, tiers);
        Assert.True(r50.Allowed);
        Assert.Equal(100_000m, r50.RefundAmount);

        var r0 = PricingEngine.EvaluateCancellationTier(now, now.AddHours(1), 200_000m, tiers);
        Assert.False(r0.Allowed);
        Assert.Equal(0m, r0.RefundAmount);
    }
}
