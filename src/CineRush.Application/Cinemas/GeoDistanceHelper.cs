namespace CineRush.Application.Cinemas;

public static class GeoDistanceHelper
{
    private const double EarthRadiusKm = 6371.0;

    /// <summary>
    /// Computes great-circle distance in kilometers between two WGS84 coordinates using the Haversine formula.
    /// </summary>
    public static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
    {
        var dLat = ToRadians(lat2 - lat1);
        var dLng = ToRadians(lng2 - lng1);
        var rLat1 = ToRadians(lat1);
        var rLat2 = ToRadians(lat2);

        var sinLat = Math.Sin(dLat / 2.0);
        var sinLng = Math.Sin(dLng / 2.0);
        var a = sinLat * sinLat + Math.Cos(rLat1) * Math.Cos(rLat2) * sinLng * sinLng;
        var c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));
        return Math.Round(EarthRadiusKm * c, 2);
    }

    private static double ToRadians(double degrees) => degrees * (Math.PI / 180.0);
}
