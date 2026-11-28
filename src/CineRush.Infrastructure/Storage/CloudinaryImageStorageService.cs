using CineRush.Application.Common.Interfaces;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AppImageUploadResult = CineRush.Application.Common.Interfaces.ImageUploadResult;

namespace CineRush.Infrastructure.Storage;

public sealed class CloudinaryOptions
{
    public const string SectionName = "Cloudinary";

    public string CloudName { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ApiSecret { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(CloudName) &&
        !string.IsNullOrWhiteSpace(ApiKey) &&
        !string.IsNullOrWhiteSpace(ApiSecret);
}

/// <summary>
/// Uploads movie posters and QR ticket PNGs to Cloudinary CDN.
/// Falls back cleanly to base64 data URI when Cloudinary credentials are omitted in local dev or tests.
/// </summary>
public sealed class CloudinaryImageStorageService : IImageStorageService
{
    private readonly CloudinaryOptions _options;
    private readonly Cloudinary? _cloudinary;
    private readonly ILogger<CloudinaryImageStorageService> _logger;

    public CloudinaryImageStorageService(
        IOptions<CloudinaryOptions> options,
        ILogger<CloudinaryImageStorageService> logger)
    {
        _options = options.Value;
        _logger = logger;

        if (_options.IsConfigured)
        {
            var account = new Account(_options.CloudName, _options.ApiKey, _options.ApiSecret);
            _cloudinary = new Cloudinary(account) { Api = { Secure = true } };
        }
    }

    public async Task<AppImageUploadResult> UploadImageAsync(
        Stream content,
        string fileName,
        string folder,
        CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null)
        {
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken);
            var base64 = Convert.ToBase64String(ms.ToArray());
            var mime = fileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                       fileName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                ? "image/jpeg"
                : "image/png";
            var fallbackId = $"inline:{folder}/{Guid.NewGuid():N}";
            _logger.LogDebug("Cloudinary not configured; using inline data URI fallback for {FileName}.", fileName);
            return new AppImageUploadResult($"data:{mime};base64,{base64}", fallbackId);
        }

        var uploadParams = new ImageUploadParams
        {
            File = new FileDescription(fileName, content),
            Folder = $"cinerush/{folder.Trim('/')}",
            UseFilename = true,
            UniqueFilename = true,
            Overwrite = false
        };

        var result = await _cloudinary.UploadAsync(uploadParams, cancellationToken);
        if (result.Error is not null || result.SecureUrl is null)
        {
            throw new InvalidOperationException($"Cloudinary upload failed: {result.Error?.Message ?? "Unknown error"}");
        }

        return new AppImageUploadResult(result.SecureUrl.ToString(), result.PublicId);
    }

    public async Task DeleteImageAsync(string publicId, CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null || string.IsNullOrWhiteSpace(publicId) || publicId.StartsWith("inline:", StringComparison.Ordinal))
            return;

        var result = await _cloudinary.DestroyAsync(new DeletionParams(publicId));
        if (result.Error is not null)
        {
            _logger.LogWarning("Cloudinary delete failed for PublicId={PublicId}: {Error}", publicId, result.Error.Message);
        }
    }
}
