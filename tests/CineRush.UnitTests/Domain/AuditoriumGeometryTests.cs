using CineRush.Application.Bookings.DTOs;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;

namespace CineRush.UnitTests.Domain;

public sealed class AuditoriumGeometryTests
{
    [Fact]
    public void Resolver_WhenGeometryColumnsAreNull_DerivesSensibleFallbackFromDimensions()
    {
        var auditorium = new Auditorium(Guid.NewGuid(), "Legacy Hall", 8, 10);
        var resolved = AuditoriumGeometryResolver.Resolve(auditorium);

        Assert.Equal("Standard", resolved.Experience);
        Assert.InRange(resolved.ScreenWidthM, 7.5, 22.0);
        Assert.InRange(resolved.ScreenHeightM, 3.2, 12.0);
        Assert.True(resolved.ScreenDistanceM >= 3.2);
        Assert.True(resolved.RiserHeightM > 0);
        Assert.NotEmpty(resolved.AisleAfterColumns);
    }

    [Fact]
    public void UpdateGeometry_ValidatesAisleColumns_AndIncrementsLayoutVersion()
    {
        var auditorium = new Auditorium(Guid.NewGuid(), "Hall 1 - IMAX", 6, 8);
        var now = DateTimeOffset.UtcNow;

        auditorium.UpdateGeometry("IMAX", 14.5, 7.6, 0.18, 4.2, 1.15, 0.62, 0.42, [2, 6], now);
        Assert.Equal("IMAX", auditorium.Experience);
        Assert.Equal(2, auditorium.LayoutVersion);
        Assert.Equal([2, 6], auditorium.ParseAisleAfterColumns());

        var ex = Assert.Throws<DomainException>(() =>
            auditorium.UpdateGeometry("IMAX", 14.5, 7.6, 0.18, 4.2, 1.15, 0.62, 0.42, [8], now));
        Assert.Equal("AUDITORIUM_AISLE_INVALID", ex.ErrorCode);
    }

    [Fact]
    public void ComputeSeatPosition_AppliesAisleOffsetAndRiserElevation()
    {
        var auditorium = new Auditorium(Guid.NewGuid(), "Hall 1", 6, 8);
        auditorium.UpdateGeometry("Standard", 10.0, 4.2, 0, 3.6, 1.0, 0.6, 0.3, [4], DateTimeOffset.UtcNow);
        var p = AuditoriumGeometryResolver.Resolve(auditorium);

        var (x4, y0, z0, _) = AuditoriumGeometryResolver.ComputeSeatPosition(0, 4, 8, SeatType.Standard, p);
        var (x5, _, _, _) = AuditoriumGeometryResolver.ComputeSeatPosition(0, 5, 8, SeatType.Standard, p);
        var (_, y2, z2, _) = AuditoriumGeometryResolver.ComputeSeatPosition(2, 4, 8, SeatType.Standard, p);

        // Gap between col 4 and col 5 includes seatPitch (0.6) + aisleWidth (1.1) = 1.7m
        Assert.Equal(1.7, Math.Round(x5 - x4, 2));
        Assert.Equal(0.6, Math.Round(y2 - y0, 2));
        Assert.Equal(2.0, Math.Round(z2 - z0, 2));
    }
}
