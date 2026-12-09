using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.UnitTests.Domain;

public sealed class Phase6WalletVoucherFoodTests
{
    [Fact]
    public void WalletAccount_CreditAndDebit_TracksImmutableLedgerAndBlocksOverdraft()
    {
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var wallet = new WalletAccount(userId, 0m);

        var e1 = wallet.Credit(200_000m, "TopUp", "Nạp ví", "key-1", null, now);
        Assert.Equal(200_000m, wallet.Balance);
        Assert.Equal(200_000m, e1.BalanceAfter);

        var e2 = wallet.Debit(120_000m, "BookingPayment", "Thanh toán vé", "key-2", null, now);
        Assert.Equal(80_000m, wallet.Balance);
        Assert.Equal(-120_000m, e2.AmountDelta);
        Assert.Equal(80_000m, e2.BalanceAfter);

        var ex = Assert.Throws<DomainException>(() =>
            wallet.Debit(100_000m, "BookingPayment", "Vượt số dư", "key-3", null, now));
        Assert.Equal("WALLET_INSUFFICIENT_BALANCE", ex.ErrorCode);
        Assert.Equal(80_000m, wallet.Balance);
    }

    [Fact]
    public void GiftCard_RedeemFullToWallet_SucceedsOnceAndRejectsSecondRedeem()
    {
        var now = DateTimeOffset.UtcNow;
        var card = new GiftCard("GC-TEST-1234", 500_000m, now.AddDays(30));

        var amount = card.RedeemFullToWallet(Guid.NewGuid(), now);
        Assert.Equal(500_000m, amount);
        Assert.Equal(0m, card.RemainingBalance);

        var ex = Assert.Throws<DomainException>(() => card.RedeemFullToWallet(Guid.NewGuid(), now));
        Assert.Equal("GIFTCARD_EMPTY", ex.ErrorCode);
    }

    [Fact]
    public void Voucher_EvaluateEligibility_ChecksMovieCinemaFormatAndPerUserLimit()
    {
        var now = DateTimeOffset.UtcNow;
        var movieId = Guid.NewGuid();
        var cinemaId = Guid.NewGuid();
        var voucher = new Voucher("IMAX50K", DiscountType.FixedAmount, 50_000m, 150_000m, null, 100, now.AddDays(-1), now.AddDays(10));
        voucher.ConfigureConditions(movieId: movieId, cinemaId: cinemaId, experience: "IMAX", maxUsesPerUser: 1);

        var wrongFormat = voucher.EvaluateEligibility(200_000m, now, movieId, cinemaId, "Standard", "ADULT", 0);
        Assert.False(wrongFormat.IsEligible);
        Assert.Contains("IMAX", wrongFormat.Reason!);

        var exceededUser = voucher.EvaluateEligibility(200_000m, now, movieId, cinemaId, "IMAX", "ADULT", 1);
        Assert.False(exceededUser.IsEligible);

        var valid = voucher.EvaluateEligibility(200_000m, now, movieId, cinemaId, "IMAX", "ADULT", 0);
        Assert.True(valid.IsEligible);
        Assert.Equal(50_000m, valid.DiscountAmount);
    }

    [Fact]
    public void CinemaFoodInventory_DecrementAndRestore_EnforcesStockBoundary()
    {
        var now = DateTimeOffset.UtcNow;
        var inv = new CinemaFoodInventory(Guid.NewGuid(), Guid.NewGuid(), stockQuantity: 3);

        inv.DecrementStock(2, now);
        Assert.Equal(1, inv.StockQuantity);

        var ex = Assert.Throws<DomainException>(() => inv.DecrementStock(2, now));
        Assert.Equal("FOOD_OUT_OF_STOCK", ex.ErrorCode);

        inv.RestoreStock(2, now);
        Assert.Equal(3, inv.StockQuantity);
    }
}
