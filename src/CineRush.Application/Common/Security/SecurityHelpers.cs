namespace CineRush.Application.Common.Security;

/// <summary>
/// Masks Personally Identifiable Information (email, phone) before writing to structured logs.
/// </summary>
public static class PiiMasker
{
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "***";

        var trimmed = email.Trim();
        var atIdx = trimmed.IndexOf('@');
        if (atIdx <= 1)
            return "***" + (atIdx >= 0 ? trimmed[atIdx..] : string.Empty);

        return $"{trimmed[0]}***{trimmed[atIdx..]}";
    }

    public static string MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return "***";

        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length < 4)
            return "***";

        return $"{digits[..2]}***{digits[^2..]}";
    }
}

/// <summary>
/// Validates uploaded image streams using binary magic bytes (not just file extensions).
/// </summary>
public static class ImageUploadValidator
{
    public const long MaxAvatarBytes = 2 * 1024 * 1024; // 2 MB
    public const long MaxPosterBytes = 5 * 1024 * 1024; // 5 MB

    public static bool HasValidImageMagicBytes(ReadOnlySpan<byte> header)
    {
        if (header.Length < 12)
            return false;

        // JPEG: FF D8 FF
        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return true;

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
            header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            return true;

        // GIF: 47 49 46 38
        if (header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38)
            return true;

        // WebP: "RIFF" .... "WEBP"
        if (header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
            header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
            return true;

        return false;
    }
}
