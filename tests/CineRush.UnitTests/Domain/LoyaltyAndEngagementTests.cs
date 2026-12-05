using CineRush.Domain.Common;
using CineRush.Domain.Entities;

namespace CineRush.UnitTests.Domain;

public sealed class LoyaltyAndEngagementTests
{
    [Fact]
    public void LoyaltyTransaction_RejectsZeroDeltaOrNegativeBalance()
    {
        var userId = Guid.NewGuid();
        Assert.Throws<DomainException>(() => new LoyaltyTransaction(userId, "Earn", 0, 100, "Invalid"));
        Assert.Throws<DomainException>(() => new LoyaltyTransaction(userId, "Redeem", -100, -1, "Overdraft"));

        var tx = new LoyaltyTransaction(userId, "Redeem", -50, 50, "Đổi voucher", idempotencyKey: "redeem:abc");
        Assert.Equal(-50, tx.PointsDelta);
        Assert.Equal(50, tx.BalanceAfter);
        Assert.Equal("redeem:abc", tx.IdempotencyKey);
    }

    [Fact]
    public void MembershipTier_NormalizesCode_AndValidatesBounds()
    {
        Assert.Throws<DomainException>(() => new MembershipTier(" ", "Bad", 0, 1m, 0m, "#000", 1));
        Assert.Throws<DomainException>(() => new MembershipTier("GOLD", "Gold", -10, 1.5m, 5m, "#eab308", 2));

        var tier = new MembershipTier("gold", "Hạng Vàng", 2000, 1.5m, 5m, "#eab308", 3);
        Assert.Equal("GOLD", tier.Code);
        Assert.Equal(1.5m, tier.EarnMultiplier);
    }

    [Fact]
    public void UserFavorite_NotifyLifecycle_Works()
    {
        var fav = new UserFavorite(Guid.NewGuid(), Guid.NewGuid(), notifyOnRelease: true);
        var now = DateTimeOffset.UtcNow;

        fav.MarkNotified(now);
        Assert.Equal(now, fav.NotifiedAt);

        fav.SetNotifyOnRelease(false, now.AddMinutes(1));
        Assert.False(fav.NotifyOnRelease);
        Assert.Null(fav.NotifiedAt);
    }

    [Fact]
    public void UserVoucher_MarkRedeemed_IsIdempotent()
    {
        var uv = new UserVoucher(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        var bookingId1 = Guid.NewGuid();
        var bookingId2 = Guid.NewGuid();
        var t1 = DateTimeOffset.UtcNow;

        uv.MarkRedeemed(bookingId1, t1);
        Assert.True(uv.IsRedeemed);
        Assert.Equal(bookingId1, uv.BookingId);

        uv.MarkRedeemed(bookingId2, t1.AddMinutes(5));
        Assert.Equal(bookingId1, uv.BookingId);
        Assert.Equal(t1, uv.RedeemedAt);
    }

    [Fact]
    public void ReviewReport_And_MovieReviewFlags_Work()
    {
        var review = new MovieReview(Guid.NewGuid(), Guid.NewGuid(), 5, "Rất hay", isVerifiedViewer: true);
        Assert.True(review.IsVerifiedViewer);
        Assert.False(review.IsHidden);

        review.SetHidden(true, DateTimeOffset.UtcNow);
        Assert.True(review.IsHidden);

        Assert.Throws<DomainException>(() => new ReviewReport(review.Id, Guid.NewGuid(), " "));
        var report = new ReviewReport(review.Id, Guid.NewGuid(), "Chứa spoiler");
        Assert.Equal("Open", report.Status);

        var resolvedAt = DateTimeOffset.UtcNow;
        report.Resolve("Actioned", resolvedAt);
        Assert.Equal("Actioned", report.Status);
        Assert.Equal(resolvedAt, report.ResolvedAt);
    }
}
