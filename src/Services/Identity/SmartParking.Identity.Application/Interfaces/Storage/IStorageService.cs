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

    /// <summary>
    /// Gets the file path inside the configured bucket when the URL points at the configured storage host;
    /// returns null for any other URL, so callers can tell our own files from external links.
    /// </summary>
    /// <param name="fileUrl">The URL to inspect.</param>
    /// <returns>The bucket-relative path, or null when the URL is not one of our stored files.</returns>
    string? GetFilePathFromUrl(string? fileUrl);
}
