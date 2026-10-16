namespace SmartParking.Identity.Application.Interfaces.Storage;

public interface IStorageService
{
    /// <summary>
    /// Uploads binary file (blob) data to storage and returns the public accessible URL.
    /// </summary>
    Task<string> UploadFileAsync(
        byte[] fileBytes,
        string fileName,
        string contentType = "image/jpeg",
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an existing file in storage by parsing its public URL or path.
    /// </summary>
    Task<bool> DeleteFileByUrlAsync(
        string fileUrl,
        CancellationToken cancellationToken = default);
}
