using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Session.Application.Common.Interfaces;

namespace SmartParking.Session.Infrastructure.Storage;

public class SupabaseSessionStorageSettings
{
    public const string SectionName = "SupabaseSettings";

    public string Url { get; set; } = string.Empty;
    public string ServiceRoleKey { get; set; } = string.Empty;
    public string SessionBucket { get; set; } = "vehicle-images";
    /// <summary>Gets or sets the private bucket for encrypted lost-ticket documents.</summary>
    public string LostTicketDocumentsBucket { get; set; } = "lost-ticket-documents";
    public string LocalFallbackDirectory { get; set; } = "/app/storage/session-images";

    /// <summary>Gets or sets the local directory used for private document objects.</summary>
    public string LostTicketDocumentsFallbackDirectory { get; set; } = "/app/storage/lost-ticket-documents";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Url) &&
        !string.IsNullOrWhiteSpace(ServiceRoleKey) &&
        !string.IsNullOrWhiteSpace(SessionBucket) &&
        !Url.Contains("your-project-id", StringComparison.OrdinalIgnoreCase) &&
        !ServiceRoleKey.StartsWith("your-", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Stores session entry/exit images on persistent local storage (/app/storage/session-images)
/// and mirrors to Supabase Storage when configured.
/// </summary>
public class SupabaseSessionImageStorage : ISessionImageStorage, ILostTicketDocumentStorage
{
    public const string HttpClientName = nameof(SupabaseSessionImageStorage);

    private readonly SupabaseSessionStorageSettings _settings;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SupabaseSessionImageStorage> _logger;
    private readonly string _baseUrl;

    public SupabaseSessionImageStorage(
        IOptions<SupabaseSessionStorageSettings> options,
        IHttpClientFactory httpClientFactory,
        ILogger<SupabaseSessionImageStorage> logger)
    {
        _settings = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _baseUrl = NormalizeBaseUrl(_settings.Url);
    }

    public async Task<string> UploadAsync(
        Guid sessionId,
        string imageKey,
        byte[] content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var extension = contentType.Contains("png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpg";
        var normalizedContentType = extension == "png" ? "image/png" : "image/jpeg";
        var safeKey = imageKey.Trim().ToLowerInvariant();
        var objectPath = $"sessions/{sessionId:N}/{safeKey}-{Guid.NewGuid():N}.{extension}";

        // 1. Always write to persistent local disk volume first so reads are instant and never fail
        try
        {
            var localFullPath = GetLocalFilePath(objectPath);
            var directory = Path.GetDirectoryName(localFullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllBytesAsync(localFullPath, content, cancellationToken);
            _logger.LogInformation("Saved session image {Path} to local persistent storage {LocalPath}.", objectPath, localFullPath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not write session image {Path} to local disk.", objectPath);
        }

        // 2. Also upload to Supabase Storage if configured
        if (_settings.IsConfigured && _baseUrl.Length > 0)
        {
            try
            {
                using var request = CreateSupabaseRequest(
                    HttpMethod.Post,
                    $"{_baseUrl}/storage/v1/object/{_settings.SessionBucket}/{objectPath}");
                request.Headers.Add("x-upsert", "true");
                request.Content = new ByteArrayContent(content);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue(normalizedContentType);

                var client = _httpClientFactory.CreateClient(HttpClientName);
                using var response = await client.SendAsync(request, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    _logger.LogInformation("Uploaded session image {Path} to Supabase bucket {Bucket}.", objectPath, _settings.SessionBucket);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Supabase upload skipped for {Path}; local storage copy is active.", objectPath);
            }
        }

        return objectPath;
    }

    public async Task<StoredSessionImage?> DownloadAsync(
        string objectPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(objectPath))
        {
            return null;
        }

        var contentType = objectPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            ? "image/png"
            : "image/jpeg";

        // 1. Check local persistent storage first
        var localFullPath = GetLocalFilePath(objectPath);
        if (File.Exists(localFullPath))
        {
            var bytes = await File.ReadAllBytesAsync(localFullPath, cancellationToken);
            return new StoredSessionImage(bytes, contentType);
        }

        // 2. Otherwise download from Supabase Storage private bucket
        if (_settings.IsConfigured && _baseUrl.Length > 0)
        {
            try
            {
                using var request = CreateSupabaseRequest(
                    HttpMethod.Get,
                    $"{_baseUrl}/storage/v1/object/authenticated/{_settings.SessionBucket}/{objectPath}");

                var client = _httpClientFactory.CreateClient(HttpClientName);
                using var response = await client.SendAsync(request, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                    var detectedMime = response.Content.Headers.ContentType?.MediaType ?? contentType;
                    return new StoredSessionImage(bytes, detectedMime);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Supabase download failed for {Path}.", objectPath);
            }
        }

        return null;
    }

    private string GetLocalFilePath(string objectPath)
    {
        var sanitized = objectPath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var baseDir = Path.IsPathRooted(_settings.LocalFallbackDirectory)
            ? _settings.LocalFallbackDirectory
            : Path.Combine(AppContext.BaseDirectory, _settings.LocalFallbackDirectory);
        return Path.Combine(baseDir, sanitized);
    }

    /// <inheritdoc />
    public async Task<string> UploadAsync(Guid sessionId, Guid documentId, byte[] content, CancellationToken cancellationToken = default)
    {
        var objectPath = $"lost-ticket-documents/{sessionId:N}/{documentId:N}.bin";
        var localPath = GetLostTicketFilePath(objectPath);
        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
        await File.WriteAllBytesAsync(localPath, content, cancellationToken);
        if (_settings.IsConfigured && _baseUrl.Length > 0)
        {
            using var request = CreateSupabaseRequest(HttpMethod.Post, $"{_baseUrl}/storage/v1/object/{_settings.LostTicketDocumentsBucket}/{sessionId:N}/{documentId:N}.bin");
            request.Headers.Add("x-upsert", "true");
            request.Content = new ByteArrayContent(content);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
        return objectPath;
    }

    /// <inheritdoc />
    public async Task<byte[]?> DownloadEncryptedAsync(string objectPath, CancellationToken cancellationToken = default)
    {
        var localPath = GetLostTicketFilePath(objectPath);
        if (File.Exists(localPath)) return await File.ReadAllBytesAsync(localPath, cancellationToken);
        var privatePath = objectPath.StartsWith("lost-ticket-documents/", StringComparison.Ordinal) ? objectPath["lost-ticket-documents/".Length..] : objectPath;
        if (!_settings.IsConfigured || _baseUrl.Length == 0) return null;
        using var request = CreateSupabaseRequest(HttpMethod.Get, $"{_baseUrl}/storage/v1/object/authenticated/{_settings.LostTicketDocumentsBucket}/{privatePath}");
        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default)
    {
        var localPath = GetLostTicketFilePath(objectPath);
        if (File.Exists(localPath)) File.Delete(localPath);
        var privatePath = objectPath.StartsWith("lost-ticket-documents/", StringComparison.Ordinal) ? objectPath["lost-ticket-documents/".Length..] : objectPath;
        if (!_settings.IsConfigured || _baseUrl.Length == 0) return;
        using var request = CreateSupabaseRequest(HttpMethod.Delete, $"{_baseUrl}/storage/v1/object/{_settings.LostTicketDocumentsBucket}/{privatePath}");
        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }

    /// <summary>Resolves a private lost-ticket object path beneath its dedicated local storage directory.</summary>
    /// <param name="objectPath">Storage object path.</param>
    /// <returns>Absolute local file path.</returns>
    private string GetLostTicketFilePath(string objectPath)
    {
        var relative = objectPath.Replace("lost-ticket-documents/", string.Empty, StringComparison.Ordinal).Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var baseDir = Path.IsPathRooted(_settings.LostTicketDocumentsFallbackDirectory)
            ? _settings.LostTicketDocumentsFallbackDirectory
            : Path.Combine(AppContext.BaseDirectory, _settings.LostTicketDocumentsFallbackDirectory);
        return Path.Combine(baseDir, relative);
    }

    private HttpRequestMessage CreateSupabaseRequest(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("apikey", _settings.ServiceRoleKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ServiceRoleKey);
        return request;
    }

    private static string NormalizeBaseUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            ? $"{uri.Scheme}://{uri.Authority}"
            : string.Empty;
    }
}
