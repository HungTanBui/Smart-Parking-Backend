using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;

namespace SmartParking.Session.Infrastructure.Storage;

/// <summary>
/// Stores encrypted lost-ticket documents only in the Supabase Storage bucket; no copy is kept on local disk.
/// </summary>
public sealed class SupabaseLostTicketDocumentStorage : ILostTicketDocumentStorage
{
    private const string LegacyPathPrefix = "lost-ticket-documents/";
    private const int MaxErrorTextLength = 500;

    private readonly SupabaseSessionStorageSettings _settings;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SupabaseLostTicketDocumentStorage> _logger;
    private readonly string _baseUrl;

    /// <summary>Initializes the storage with the shared Supabase settings and named HTTP client.</summary>
    /// <param name="options">Supabase storage settings bound from configuration.</param>
    /// <param name="httpClientFactory">Factory returning the named Supabase HTTP client.</param>
    /// <param name="logger">Logger for Supabase failures.</param>
    public SupabaseLostTicketDocumentStorage(
        IOptions<SupabaseSessionStorageSettings> options,
        IHttpClientFactory httpClientFactory,
        ILogger<SupabaseLostTicketDocumentStorage> logger)
    {
        _settings = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _baseUrl = NormalizeBaseUrl(_settings.Url);
    }

    /// <summary>Gets whether the Supabase URL, service role key and bucket are usable.</summary>
    private bool IsSupabaseConfigured => _settings.IsConfigured && _baseUrl.Length > 0;

    /// <summary>Fails startup outside Development when lost-ticket documents have no Supabase destination.</summary>
    /// <param name="settings">Supabase storage settings to validate.</param>
    /// <param name="isDevelopment">Whether the application runs in the Development environment.</param>
    /// <exception cref="InvalidOperationException">Thrown outside Development when Supabase is not configured.</exception>
    public static void EnsureConfiguredOutsideDevelopment(SupabaseSessionStorageSettings settings, bool isDevelopment)
    {
        if (isDevelopment || settings.IsConfigured)
        {
            return;
        }

        throw new InvalidOperationException(
            "SupabaseSettings:Url and SupabaseSettings:ServiceRoleKey must configure the lost-ticket document bucket outside Development.");
    }

    /// <inheritdoc />
    /// <exception cref="ServiceUnavailableException">Supabase is not configured, or it rejected the upload.</exception>
    public async Task<string> UploadAsync(Guid sessionId, Guid documentId, byte[] content, CancellationToken cancellationToken = default)
    {
        EnsureSupabaseConfigured();
        var objectPath = $"{sessionId:N}/{documentId:N}.bin";
        using var request = CreateSupabaseRequest(HttpMethod.Post,
            $"{_baseUrl}/storage/v1/object/{_settings.LostTicketDocumentsBucket}/{objectPath}");
        request.Headers.Add("x-upsert", "true");
        request.Content = new ByteArrayContent(content);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        using var response = await SendAsync(request, SessionMessages.LostTicketDocumentUploadFailed, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            _logger.LogInformation("Uploaded lost-ticket document to Supabase bucket {Bucket}.", _settings.LostTicketDocumentsBucket);
            return objectPath;
        }

        var error = await DescribeErrorAsync(response, cancellationToken);
        _logger.LogWarning("Supabase lost-ticket document upload failed. Bucket={Bucket} Status={StatusCode} Error={Error}",
            _settings.LostTicketDocumentsBucket, (int)response.StatusCode, error);
        throw new ServiceUnavailableException(SessionMessages.LostTicketDocumentUploadFailed);
    }

    /// <inheritdoc />
    /// <exception cref="ServiceUnavailableException">Supabase is not configured, or it rejected the download.</exception>
    public async Task<byte[]?> DownloadEncryptedAsync(string objectPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(objectPath))
        {
            return null;
        }

        EnsureSupabaseConfigured();
        var privatePath = NormalizeObjectPath(objectPath);
        using var request = CreateSupabaseRequest(HttpMethod.Get,
            $"{_baseUrl}/storage/v1/object/authenticated/{_settings.LostTicketDocumentsBucket}/{privatePath}");

        using var response = await SendAsync(request, SessionMessages.LostTicketDocumentViewFailed, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var error = await DescribeErrorAsync(response, cancellationToken);
            if (IsObjectNotFound(response.StatusCode, error))
            {
                _logger.LogWarning("Lost-ticket document object is missing from Supabase bucket {Bucket}.", _settings.LostTicketDocumentsBucket);
                return null;
            }

            _logger.LogWarning("Supabase lost-ticket document download failed. Bucket={Bucket} Status={StatusCode} Error={Error}",
                _settings.LostTicketDocumentsBucket, (int)response.StatusCode, error);
            throw new ServiceUnavailableException(SessionMessages.LostTicketDocumentViewFailed);
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    /// <inheritdoc />
    /// <exception cref="ServiceUnavailableException">Supabase is not configured, or it rejected the delete.</exception>
    public async Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(objectPath))
        {
            return;
        }

        EnsureSupabaseConfigured();
        var privatePath = NormalizeObjectPath(objectPath);
        using var request = CreateSupabaseRequest(HttpMethod.Delete,
            $"{_baseUrl}/storage/v1/object/{_settings.LostTicketDocumentsBucket}/{privatePath}");

        using var response = await SendAsync(request, SessionMessages.LostTicketDocumentDeleteFailed, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var error = await DescribeErrorAsync(response, cancellationToken);
        if (IsObjectNotFound(response.StatusCode, error))
        {
            return;
        }

        _logger.LogWarning("Supabase lost-ticket document delete failed. Bucket={Bucket} Status={StatusCode} Error={Error}",
            _settings.LostTicketDocumentsBucket, (int)response.StatusCode, error);
        throw new ServiceUnavailableException(SessionMessages.LostTicketDocumentDeleteFailed);
    }

    /// <summary>Throws the typed not-configured error and logs a warning when Supabase is unavailable.</summary>
    /// <exception cref="ServiceUnavailableException">Thrown when the Supabase destination is not configured.</exception>
    private void EnsureSupabaseConfigured()
    {
        if (IsSupabaseConfigured)
        {
            return;
        }

        _logger.LogWarning("Lost-ticket document storage is not configured; set SupabaseSettings:Url and SupabaseSettings:ServiceRoleKey.");
        throw new ServiceUnavailableException(SessionMessages.LostTicketDocumentStorageNotConfigured);
    }

    /// <summary>Sends a Supabase request, turning timeouts and transport failures into the typed storage error.</summary>
    /// <param name="request">Request to send.</param>
    /// <param name="failureMessage">Vietnamese message carried by the thrown error.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The Supabase response.</returns>
    /// <exception cref="ServiceUnavailableException">Thrown when Supabase cannot be reached.</exception>
    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string failureMessage, CancellationToken cancellationToken)
    {
        try
        {
            var client = _httpClientFactory.CreateClient(SupabaseSessionImageStorage.HttpClientName);
            return await client.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            _logger.LogWarning(exception, "Supabase lost-ticket document request failed. Bucket={Bucket}", _settings.LostTicketDocumentsBucket);
            throw new ServiceUnavailableException(failureMessage, exception);
        }
    }

    /// <summary>
    /// Tells whether a failed Storage API answer means the object itself does not exist. Supabase often answers a
    /// missing object with HTTP 400 and a body carrying statusCode "404", so the body is checked as well. A missing
    /// bucket is a configuration error and is never treated as a missing object.
    /// </summary>
    /// <param name="statusCode">HTTP status of the answer.</param>
    /// <param name="errorText">Body of the answer (possibly truncated).</param>
    /// <returns>True when the object is missing and the bucket exists.</returns>
    internal static bool IsObjectNotFound(HttpStatusCode statusCode, string errorText)
    {
        if (errorText.Contains("Bucket not found", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return statusCode == HttpStatusCode.NotFound
            || errorText.Contains("\"statusCode\":\"404\"", StringComparison.Ordinal)
            || errorText.Contains("Object not found", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads Supabase's error text for logging, capped so a large body cannot flood the log.</summary>
    /// <param name="response">Failed response.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The response text, or an empty string when it cannot be read.</returns>
    private static async Task<string> DescribeErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            return text.Length <= MaxErrorTextLength ? text : text[..MaxErrorTextLength];
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            return string.Empty;
        }
    }

    /// <summary>Removes the legacy <c>lost-ticket-documents/</c> prefix rows stored before the move to Supabase-only paths.</summary>
    /// <param name="objectPath">Stored object path.</param>
    /// <returns>Object path relative to the bucket.</returns>
    private static string NormalizeObjectPath(string objectPath) =>
        objectPath.StartsWith(LegacyPathPrefix, StringComparison.Ordinal) ? objectPath[LegacyPathPrefix.Length..] : objectPath;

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
