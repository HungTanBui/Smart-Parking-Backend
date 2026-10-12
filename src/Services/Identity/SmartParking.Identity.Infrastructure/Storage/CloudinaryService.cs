using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Identity.Application.Interfaces.Storage;

namespace SmartParking.Identity.Infrastructure.Storage;

public class CloudinaryService : ICloudinaryService
{
    private readonly CloudinarySettings _settings;
    private readonly ILogger<CloudinaryService> _logger;
    private readonly Cloudinary? _cloudinary;

    public CloudinaryService(IOptions<CloudinarySettings> options, ILogger<CloudinaryService> logger)
    {
        _settings = options.Value;
        _logger = logger;

        if (!IsPlaceholderCredentials(_settings.CloudName, _settings.ApiKey, _settings.ApiSecret))
        {
            var account = new Account(_settings.CloudName, _settings.ApiKey, _settings.ApiSecret);
            _cloudinary = new Cloudinary(account)
            {
                Api = { Secure = true }
            };
        }
    }

    public async Task<string> UploadImageAsync(
        byte[] imageBytes,
        string fileName,
        string folder = "smartparking/avatars",
        CancellationToken cancellationToken = default)
    {
        if (_cloudinary == null)
        {
            throw new InvalidOperationException(
                "Chưa cấu hình tài khoản Cloudinary hợp lệ (CLOUDINARY_CLOUD_NAME, CLOUDINARY_API_KEY, CLOUDINARY_API_SECRET) trong file .env hoặc appsettings.json.");
        }

        using var stream = new MemoryStream(imageBytes);
        var uploadParams = new ImageUploadParams
        {
            File = new FileDescription(fileName, stream),
            Folder = folder,
            Overwrite = true,
            Transformation = new Transformation().Width(500).Height(500).Crop("fill").Gravity("auto")
        };

        var uploadResult = await _cloudinary.UploadAsync(uploadParams, cancellationToken);
        if (uploadResult.Error != null)
        {
            _logger.LogError("Cloudinary upload failed: {ErrorMessage}", uploadResult.Error.Message);
            throw new InvalidOperationException($"Lỗi tải ảnh lên Cloudinary: {uploadResult.Error.Message}");
        }

        var secureUrl = uploadResult.SecureUrl.ToString();
        _logger.LogInformation("Successfully uploaded image to Cloudinary: {Url}", secureUrl);
        return secureUrl;
    }

    public async Task<bool> DeleteImageByUrlAsync(string imageUrl, CancellationToken cancellationToken = default)
    {
        if (_cloudinary == null || string.IsNullOrWhiteSpace(imageUrl))
        {
            return false;
        }

        var publicId = ExtractPublicIdFromUrl(imageUrl);
        if (string.IsNullOrWhiteSpace(publicId))
        {
            return false;
        }

        try
        {
            var deletionParams = new DeletionParams(publicId)
            {
                ResourceType = ResourceType.Image
            };

            var result = await _cloudinary.DestroyAsync(deletionParams);
            if (result.Error != null)
            {
                _logger.LogWarning("Failed to delete old image on Cloudinary (PublicId: {PublicId}): {Error}",
                    publicId, result.Error.Message);
                return false;
            }

            _logger.LogInformation("Deleted old image from Cloudinary (PublicId: {PublicId}, Result: {Result}).",
                publicId, result.Result);
            return string.Equals(result.Result, "ok", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Exception occurred while deleting old image from Cloudinary (PublicId: {PublicId}).", publicId);
            return false;
        }
    }

    /// <summary>
    /// Extracts the Cloudinary Public ID (including folder path, without file extension) from a Cloudinary URL.
    /// Example: https://res.cloudinary.com/demo/image/upload/v1700000000/smartparking/avatars/avatar_123.jpg
    /// -> "smartparking/avatars/avatar_123"
    /// </summary>
    public static string? ExtractPublicIdFromUrl(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
            return null;

        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri))
            return null;

        if (!uri.Host.Contains("cloudinary.com", StringComparison.OrdinalIgnoreCase))
            return null;

        var path = uri.AbsolutePath;
        var uploadMarker = "/upload/";
        var uploadIndex = path.IndexOf(uploadMarker, StringComparison.OrdinalIgnoreCase);
        if (uploadIndex < 0)
            return null;

        var afterUpload = path[(uploadIndex + uploadMarker.Length)..];

        // Strip version segment if present (e.g., "v1712345678/")
        if (afterUpload.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            var slashIndex = afterUpload.IndexOf('/');
            if (slashIndex > 1 && afterUpload[1..slashIndex].All(char.IsDigit))
            {
                afterUpload = afterUpload[(slashIndex + 1)..];
            }
        }

        // Remove file extension (.jpg, .png, .webp, etc.)
        var lastDotIndex = afterUpload.LastIndexOf('.');
        var lastSlashIndex = afterUpload.LastIndexOf('/');
        if (lastDotIndex > lastSlashIndex && lastDotIndex > 0)
        {
            afterUpload = afterUpload[..lastDotIndex];
        }

        return string.IsNullOrWhiteSpace(afterUpload) ? null : Uri.UnescapeDataString(afterUpload);
    }

    private static bool IsPlaceholderCredentials(string? cloudName, string? apiKey, string? apiSecret)
    {
        if (string.IsNullOrWhiteSpace(cloudName) ||
            string.IsNullOrWhiteSpace(apiKey) ||
            string.IsNullOrWhiteSpace(apiSecret))
        {
            return true;
        }

        return cloudName.Equals("your-cloud-name", StringComparison.OrdinalIgnoreCase) ||
               apiKey.Equals("your-api-key", StringComparison.OrdinalIgnoreCase) ||
               apiSecret.Equals("your-api-secret", StringComparison.OrdinalIgnoreCase);
    }
}
