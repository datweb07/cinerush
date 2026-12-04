using System.Globalization;
using System.Text.RegularExpressions;

namespace CineRush.Web.Infrastructure;

/// <summary>
/// Converts standard YouTube URLs into privacy-enhanced youtube-nocookie.com embed URLs
/// and builds free OpenStreetMap iframe embed URLs without requiring any paid API key.
/// </summary>
public static partial class MediaEmbedHelper
{
    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$", RegexOptions.CultureInvariant)]
    private static partial Regex YoutubeIdRegex();

    public static string? BuildYouTubeNoCookieEmbedUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return null;

        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme is not ("https" or "http"))
            return null;

        var host = uri.Host.ToLowerInvariant();
        string? videoId = null;

        if (host is "youtu.be" or "www.youtu.be")
        {
            videoId = uri.AbsolutePath.Trim('/').Split('/').FirstOrDefault();
        }
        else if (host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "www.youtube-nocookie.com" or "youtube-nocookie.com")
        {
            if (uri.AbsolutePath.StartsWith("/embed/", StringComparison.OrdinalIgnoreCase))
            {
                videoId = uri.AbsolutePath["/embed/".Length..].Split('/').FirstOrDefault();
            }
            else if (uri.AbsolutePath.StartsWith("/shorts/", StringComparison.OrdinalIgnoreCase))
            {
                videoId = uri.AbsolutePath["/shorts/".Length..].Split('/').FirstOrDefault();
            }
            else
            {
                var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
                foreach (var pair in query)
                {
                    var kv = pair.Split('=', 2);
                    if (kv.Length == 2 && string.Equals(kv[0], "v", StringComparison.OrdinalIgnoreCase))
                    {
                        videoId = Uri.UnescapeDataString(kv[1]);
                        break;
                    }
                }
            }
        }

        if (string.IsNullOrWhiteSpace(videoId) || !YoutubeIdRegex().IsMatch(videoId))
            return null;

        return $"https://www.youtube-nocookie.com/embed/{videoId}?rel=0&autoplay=1";
    }

    public static string? BuildOpenStreetMapEmbedUrl(double? latitude, double? longitude)
    {
        if (!latitude.HasValue || !longitude.HasValue)
            return null;

        var lat = latitude.Value;
        var lng = longitude.Value;
        const double delta = 0.008;

        var left = (lng - delta).ToString("F6", CultureInfo.InvariantCulture);
        var bottom = (lat - delta).ToString("F6", CultureInfo.InvariantCulture);
        var right = (lng + delta).ToString("F6", CultureInfo.InvariantCulture);
        var top = (lat + delta).ToString("F6", CultureInfo.InvariantCulture);
        var markerLat = lat.ToString("F6", CultureInfo.InvariantCulture);
        var markerLng = lng.ToString("F6", CultureInfo.InvariantCulture);

        return $"https://www.openstreetmap.org/export/embed.html?bbox={left}%2C{bottom}%2C{right}%2C{top}&layer=mapnik&marker={markerLat}%2C{markerLng}";
    }

    public static string? BuildOpenStreetMapDirectUrl(double? latitude, double? longitude)
    {
        if (!latitude.HasValue || !longitude.HasValue)
            return null;

        var lat = latitude.Value.ToString("F6", CultureInfo.InvariantCulture);
        var lng = longitude.Value.ToString("F6", CultureInfo.InvariantCulture);
        return $"https://www.openstreetmap.org/?mlat={lat}&mlon={lng}#map=16/{lat}/{lng}";
    }
}
