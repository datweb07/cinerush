using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.UnitTests.Domain;

public class ShowtimeSeatTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Hold_AvailableSeat_SetsHeldWithEightMinuteTtl()
    {
        var seat = new ShowtimeSeat(Guid.NewGuid(), Guid.NewGuid(), 90_000m);
        var userId = Guid.NewGuid();

        seat.Hold(userId, BaseTime);

        Assert.Equal(ShowtimeSeatStatus.Held, seat.Status);
        Assert.Equal(userId, seat.HeldByUserId);
        Assert.Equal(BaseTime.AddMinutes(8), seat.HoldExpiresAt);
        Assert.False(seat.IsEffectivelyAvailable(BaseTime.AddMinutes(5)));
    }

    [Fact]
    public void Hold_WhenHeldByAnotherUserAndNotExpired_ThrowsDomainException()
    {
        var seat = new ShowtimeSeat(Guid.NewGuid(), Guid.NewGuid(), 90_000m);
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        seat.Hold(userA, BaseTime);

        var ex = Assert.Throws<DomainException>(() => seat.Hold(userB, BaseTime.AddMinutes(3)));
        Assert.Equal("SEAT_ALREADY_HELD", ex.ErrorCode);
    }

    [Fact]
    public void Hold_WhenPreviousHoldExpired_AllowsNewUserViaLazyExpiryCheck()
    {
        // Proves cold-start resilience: even if no background sweeper ran, an expired hold is treated as available.
        var seat = new ShowtimeSeat(Guid.NewGuid(), Guid.NewGuid(), 90_000m);
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        seat.Hold(userA, BaseTime);
        var afterExpiry = BaseTime.AddMinutes(9);

        Assert.True(seat.IsEffectivelyAvailable(afterExpiry));
        Assert.Equal(ShowtimeSeatStatus.Available, seat.GetEffectiveStatus(afterExpiry));

        seat.Hold(userB, afterExpiry);

        Assert.Equal(ShowtimeSeatStatus.Held, seat.Status);
        Assert.Equal(userB, seat.HeldByUserId);
        Assert.Equal(afterExpiry.AddMinutes(8), seat.HoldExpiresAt);
    }

    [Fact]
    public void Release_ByNonOwnerWhileActive_ThrowsDomainException()
    {
        var seat = new ShowtimeSeat(Guid.NewGuid(), Guid.NewGuid(), 90_000m);
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        seat.Hold(userA, BaseTime);

        var ex = Assert.Throws<DomainException>(() => seat.Release(userB, BaseTime.AddMinutes(1)));
        Assert.Equal("SEAT_HELD_BY_ANOTHER_USER", ex.ErrorCode);
    }

    [Fact]
    public void MarkSold_FromActiveHold_MarksSeatSoldAndPreventsReHold()
    {
        var seat = new ShowtimeSeat(Guid.NewGuid(), Guid.NewGuid(), 90_000m);
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();

        seat.Hold(userId, BaseTime);
        seat.MarkSold(bookingId, userId, BaseTime.AddMinutes(2));

        Assert.Equal(ShowtimeSeatStatus.Sold, seat.Status);
        Assert.Equal(bookingId, seat.BookingId);
        Assert.Null(seat.HoldExpiresAt);

        var ex = Assert.Throws<DomainException>(() => seat.Hold(Guid.NewGuid(), BaseTime.AddMinutes(30)));
        Assert.Equal("SEAT_ALREADY_SOLD", ex.ErrorCode);
    }
}
