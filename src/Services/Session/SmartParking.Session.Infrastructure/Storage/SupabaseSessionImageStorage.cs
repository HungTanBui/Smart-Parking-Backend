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

    /// <summary>Gets whether the Supabase URL, service role key and the session image bucket are usable.</summary>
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
public class SupabaseSessionImageStorage : ISessionImageStorage
{
    public const string HttpClientName = nameof(SupabaseSessionImageStorage);

    private readonly SupabaseSessionStorageSettings _settings;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SupabaseSessionImageStorage> _logger;
    private readonly string _baseUrl;

    /// <summary>Initializes the image storage with the Supabase settings and named HTTP client.</summary>
    /// <param name="options">Supabase storage settings bound from configuration.</param>
    /// <param name="httpClientFactory">Factory returning the named Supabase HTTP client.</param>
    /// <param name="logger">Logger for upload and download diagnostics.</param>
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

    /// <summary>Builds a Supabase request authenticated with the service role key.</summary>
    /// <param name="method">HTTP method.</param>
    /// <param name="url">Absolute request URL.</param>
    /// <returns>The authenticated request.</returns>
    private HttpRequestMessage CreateSupabaseRequest(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("apikey", _settings.ServiceRoleKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ServiceRoleKey);
        return request;
    }

    /// <summary>Extracts the scheme and authority from the configured Supabase URL.</summary>
    /// <param name="url">Configured URL.</param>
    /// <returns>The normalized base URL, or an empty string when the URL is missing or invalid.</returns>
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
