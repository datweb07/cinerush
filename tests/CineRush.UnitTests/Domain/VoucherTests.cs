using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.UnitTests.Domain;

public class VoucherTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CalculateDiscount_PercentageWithMaxCap_RespectsCap()
    {
        var voucher = new Voucher("SAVE20", DiscountType.Percentage, 20m, 100_000m, 50_000m, 10, Now.AddDays(-1), Now.AddDays(5));

        var discount = voucher.CalculateDiscount(400_000m, Now);

        Assert.Equal(50_000m, discount);
    }

    [Fact]
    public void CalculateDiscount_FixedAmountExceedingSubtotal_CapsAtSubtotal()
    {
        var voucher = new Voucher("FLAT100", DiscountType.FixedAmount, 100_000m, 0m, null, 10, Now.AddDays(-1), Now.AddDays(5));

        var discount = voucher.CalculateDiscount(80_000m, Now);

        Assert.Equal(80_000m, discount);
    }

    [Fact]
    public void CalculateDiscount_BelowMinOrderAmount_ThrowsDomainException()
    {
        var voucher = new Voucher("MIN150", DiscountType.FixedAmount, 30_000m, 150_000m, null, 10, Now.AddDays(-1), Now.AddDays(5));

        var ex = Assert.Throws<DomainException>(() => voucher.CalculateDiscount(120_000m, Now));
        Assert.Equal("VOUCHER_MIN_ORDER_NOT_MET", ex.ErrorCode);
    }

    [Fact]
    public void Redeem_WhenUsageLimitReached_ThrowsDomainException()
    {
        var voucher = new Voucher("ONCE", DiscountType.FixedAmount, 20_000m, 0m, null, 1, Now.AddDays(-1), Now.AddDays(5));

        voucher.Redeem(100_000m, Now);
        Assert.Equal(1, voucher.UsedCount);

        var ex = Assert.Throws<DomainException>(() => voucher.Redeem(100_000m, Now));
        Assert.Equal("VOUCHER_LIMIT_REACHED", ex.ErrorCode);
    }

    [Fact]
    public void CalculateDiscount_ExpiredVoucher_ThrowsDomainException()
    {
        var voucher = new Voucher("OLD", DiscountType.Percentage, 10m, 0m, null, 10, Now.AddDays(-10), Now.AddDays(-1));

        var ex = Assert.Throws<DomainException>(() => voucher.CalculateDiscount(100_000m, Now));
        Assert.Equal("VOUCHER_EXPIRED", ex.ErrorCode);
    }
}
