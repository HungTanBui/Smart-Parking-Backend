namespace SmartParking.Identity.Application.Interfaces.Storage;

public interface ICloudinaryService
{
    /// <summary>
    /// Uploads binary image (blob) data to Cloudinary and returns the secure URL.
    /// </summary>
    Task<string> UploadImageAsync(
        byte[] imageBytes,
        string fileName,
        string folder = "smartparking/avatars",
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an existing image on Cloudinary by extracting its Public ID from the URL.
    /// </summary>
    Task<bool> DeleteImageByUrlAsync(
        string imageUrl,
        CancellationToken cancellationToken = default);
}
