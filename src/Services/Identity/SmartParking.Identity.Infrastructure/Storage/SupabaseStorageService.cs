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

        var filePath = ExtractFilePathFromUrl(fileUrl, _settings.StorageBucket);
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

    public static string? ExtractFilePathFromUrl(string? fileUrl, string bucket)
    {
        if (string.IsNullOrWhiteSpace(fileUrl) || string.IsNullOrWhiteSpace(bucket))
            return null;

        if (!Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri))
            return null;

        var path = uri.AbsolutePath;
        var publicPrefix = $"/storage/v1/object/public/{bucket}/";
        var standardPrefix = $"/storage/v1/object/{bucket}/";

        int index = path.IndexOf(publicPrefix, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            var relative = path[(index + publicPrefix.Length)..];
            return string.IsNullOrWhiteSpace(relative) ? null : Uri.UnescapeDataString(relative);
        }

        index = path.IndexOf(standardPrefix, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            var relative = path[(index + standardPrefix.Length)..];
            return string.IsNullOrWhiteSpace(relative) ? null : Uri.UnescapeDataString(relative);
        }

        return null;
    }
}
