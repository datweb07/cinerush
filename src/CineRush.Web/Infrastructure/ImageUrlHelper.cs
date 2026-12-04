namespace CineRush.Web.Infrastructure;

/// <summary>
/// Generates responsive Cloudinary transformation URLs (f_auto, q_auto) when the image is hosted on Cloudinary,
/// and passes through external or inline URLs untouched.
/// </summary>
public static class ImageUrlHelper
{
    private const string UploadSegment = "/image/upload/";

    public static string Optimize(string? url, int width = 480)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        if (!url.Contains("res.cloudinary.com", StringComparison.OrdinalIgnoreCase))
            return url;

        var idx = url.IndexOf(UploadSegment, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
            return url;

        var prefix = url[..(idx + UploadSegment.Length)];
        var suffix = url[(idx + UploadSegment.Length)..];
        if (suffix.StartsWith("f_auto", StringComparison.OrdinalIgnoreCase))
            return url;

        return $"{prefix}f_auto,q_auto,w_{width},c_limit/{suffix}";
    }

    public static string? BuildSrcSet(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !url.Contains("res.cloudinary.com", StringComparison.OrdinalIgnoreCase) ||
            !url.Contains(UploadSegment, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return $"{Optimize(url, 320)} 320w, {Optimize(url, 480)} 480w, {Optimize(url, 720)} 720w";
    }
}
