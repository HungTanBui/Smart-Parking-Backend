using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Identity.Application.Interfaces.Storage;

namespace SmartParking.Identity.Infrastructure.Storage;

public class SupabaseStorageService : IStorageService
{
    private readonly HttpClient _httpClient;
    private readonly SupabaseStorageSettings _settings;
    private readonly ILogger<SupabaseStorageService> _logger;
    private readonly string _baseUrl;

    public SupabaseStorageService(
        HttpClient httpClient,
        IOptions<SupabaseStorageSettings> options,
        ILogger<SupabaseStorageService> logger)
    {
        _httpClient = httpClient;
        _settings = options.Value;
        _logger = logger;
        _baseUrl = NormalizeBaseUrl(_settings.Url);
    }

    public async Task<string> UploadFileAsync(
        byte[] fileBytes,
        string fileName,
        string contentType = "image/jpeg",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_baseUrl) || string.IsNullOrWhiteSpace(_settings.ServiceRoleKey))
        {
            throw new InvalidOperationException(
                "Chưa cấu hình tài khoản Supabase Storage hợp lệ (SUPABASE_URL, SUPABASE_SERVICE_ROLE_KEY) trong file .env hoặc appsettings.json.");
        }

        var normalizedFileName = fileName.TrimStart('/');
        var requestUrl = $"{_baseUrl}/storage/v1/object/{_settings.StorageBucket}/{normalizedFileName}";

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUrl);
        request.Headers.Add("apikey", _settings.ServiceRoleKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ServiceRoleKey);
        request.Headers.Add("x-upsert", "true");

        using var content = new ByteArrayContent(fileBytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Content = content;

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Supabase Storage upload failed with status {StatusCode}: {Error}", response.StatusCode, errorBody);
            throw new InvalidOperationException($"Lỗi tải ảnh lên Supabase Storage ({response.StatusCode}): {errorBody}");
        }

        var publicUrl = $"{_baseUrl}/storage/v1/object/public/{_settings.StorageBucket}/{normalizedFileName}";
        _logger.LogInformation("Successfully uploaded file to Supabase Storage: {Url}", publicUrl);
        return publicUrl;
    }

    public async Task<bool> DeleteFileByUrlAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_baseUrl) ||
            string.IsNullOrWhiteSpace(_settings.ServiceRoleKey) ||
            string.IsNullOrWhiteSpace(fileUrl))
        {
            return false;
        }

        var filePath = GetFilePathFromUrl(fileUrl);
        if (string.IsNullOrWhiteSpace(filePath))
        {
            _logger.LogInformation("URL '{Url}' không thuộc bucket '{Bucket}' trên Supabase Storage, bỏ qua việc xóa.",
                fileUrl, _settings.StorageBucket);
            return false;
        }

        try
        {
            var requestUrl = $"{_baseUrl}/storage/v1/object/{_settings.StorageBucket}";
            using var request = new HttpRequestMessage(HttpMethod.Delete, requestUrl);
            request.Headers.Add("apikey", _settings.ServiceRoleKey);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ServiceRoleKey);

            var payload = JsonSerializer.Serialize(new { prefixes = new[] { filePath } });
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("Failed to delete file from Supabase Storage (Path: {Path}, Status: {StatusCode}): {Error}",
                    filePath, response.StatusCode, errorBody);
                return false;
            }

            _logger.LogInformation("Deleted file from Supabase Storage: {Path}", filePath);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Exception occurred while deleting file from Supabase Storage (Path: {Path}).", filePath);
            return false;
        }
    }

    public static string NormalizeBaseUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            return url.Trim().TrimEnd('/');

        return $"{uri.Scheme}://{uri.Authority}".TrimEnd('/');
    }

    /// <inheritdoc />
    public string? GetFilePathFromUrl(string? fileUrl) =>
        ExtractFilePathFromUrl(fileUrl, _settings.StorageBucket, _baseUrl);

    /// <summary>
    /// Extracts the bucket-relative file path from a Supabase Storage URL, only when the URL is on the configured
    /// storage origin and inside the given bucket.
    /// </summary>
    /// <param name="fileUrl">The URL to inspect.</param>
    /// <param name="bucket">The bucket the file must belong to.</param>
    /// <param name="storageBaseUrl">The configured Supabase origin (scheme + host); empty means nothing matches.</param>
    /// <returns>The relative path, or null when the URL is foreign, outside the bucket or unsafe.</returns>
    public static string? ExtractFilePathFromUrl(string? fileUrl, string bucket, string? storageBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(fileUrl) || string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(storageBaseUrl))
            return null;

        if (!Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri) ||
            !Uri.TryCreate(storageBaseUrl, UriKind.Absolute, out var baseUri))
            return null;

        // The delete call runs with the service role key, so a look-alike URL on another host must never map to a path.
        if (!string.Equals(uri.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(uri.Authority, baseUri.Authority, StringComparison.OrdinalIgnoreCase))
            return null;

        var path = uri.AbsolutePath;
        foreach (var prefix in new[] { $"/storage/v1/object/public/{bucket}/", $"/storage/v1/object/{bucket}/" })
        {
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var relative = Uri.UnescapeDataString(path[prefix.Length..]);
                return IsSafeRelativePath(relative) ? relative : null;
            }
        }

        return null;
    }

    private static bool IsSafeRelativePath(string relative) =>
        !string.IsNullOrWhiteSpace(relative) &&
        !relative.StartsWith('/') &&
        !relative.Contains('\\') &&
        !relative.Split('/').Any(segment => segment is ".." or ".");
}
