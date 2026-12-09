using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.UnitTests.Domain;

public sealed class ShiftAndSeatBlockDomainTests
{
    [Fact]
    public void CashShift_OpenRecordAndClose_ComputesVarianceAndPreventsReclose()
    {
        var now = DateTimeOffset.UtcNow;
        var shift = new CashShift(Guid.NewGuid(), Guid.NewGuid(), openingCash: 1_000_000m, openedAt: now);

        shift.RecordSale(cashAmount: 250_000m, cardOrTransferAmount: 400_000m, walletAmount: 100_000m, utcNow: now.AddMinutes(30));
        Assert.Equal(1_250_000m, shift.ExpectedCash);
        Assert.Equal(400_000m, shift.CardAndTransferTotal);
        Assert.Equal(100_000m, shift.WalletTotal);

        shift.Close(actualCash: 1_240_000m, notes: "Thiếu 10k tiền lẻ", closedAt: now.AddHours(8));
        Assert.Equal("Closed", shift.Status);
        Assert.Equal(-10_000m, shift.Variance);

        var ex = Assert.Throws<DomainException>(() => shift.Close(1_250_000m, null, now.AddHours(9)));
        Assert.Equal("SHIFT_ALREADY_CLOSED", ex.ErrorCode);
    }

    [Fact]
    public void Showtime_SalesLockAndClose_UpdatesStatusCleanly()
    {
        var now = DateTimeOffset.UtcNow;
        var showtime = new Showtime(Guid.NewGuid(), Guid.NewGuid(), now.AddHours(2), now.AddHours(4), 100_000m);

        Assert.False(showtime.SalesLocked);
        showtime.SetSalesLocked(true, now);
        Assert.True(showtime.SalesLocked);

        showtime.Close(now.AddHours(5));
        Assert.Equal(ShowtimeStatus.Completed, showtime.Status);
        Assert.True(showtime.SalesLocked);
    }

    [Fact]
    public void SeatBlock_Lifecycle_BlocksAndReleases()
    {
        var now = DateTimeOffset.UtcNow;
        var block = new SeatBlock(Guid.NewGuid(), Guid.NewGuid(), "Maintenance", "Ghế lỏng tay vịn", Guid.NewGuid());
        Assert.True(block.IsActive);

        block.Release(now);
        Assert.False(block.IsActive);
    }
}
