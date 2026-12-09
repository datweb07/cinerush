using CineRush.Application.Cinemas;

namespace CineRush.UnitTests.Domain;

public sealed class GeoDistanceHelperTests
{
    [Fact]
    public void HaversineKm_SamePoint_ReturnsZero()
    {
        var km = GeoDistanceHelper.HaversineKm(10.7745, 106.7037, 10.7745, 106.7037);
        Assert.Equal(0, km);
    }

    [Fact]
    public void HaversineKm_District1ToThuDuc_ReturnsExpectedApproximateDistance()
    {
        // District 1 (~10.7745, 106.7037) to Thu Duc (~10.8506, 106.7719) is ~11.2 km
        var km = GeoDistanceHelper.HaversineKm(10.7745, 106.7037, 10.8506, 106.7719);
        Assert.InRange(km, 9.0, 14.0);
    }
}
