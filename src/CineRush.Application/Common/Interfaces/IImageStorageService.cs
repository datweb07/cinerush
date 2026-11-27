namespace CineRush.Application.Common.Interfaces;

public sealed record ImageUploadResult(string Url, string PublicId);

/// <summary>
/// Abstraction for cloud image storage (implemented with Cloudinary in Infrastructure).
/// </summary>
public interface IImageStorageService
{
    Task<ImageUploadResult> UploadImageAsync(
        Stream content,
        string fileName,
        string folder,
        CancellationToken cancellationToken = default);

    Task DeleteImageAsync(string publicId, CancellationToken cancellationToken = default);
}
