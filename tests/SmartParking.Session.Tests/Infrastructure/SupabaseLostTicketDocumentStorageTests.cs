using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Infrastructure.Storage;

namespace SmartParking.Session.Tests.Infrastructure;

/// <summary>Verifies lost-ticket documents are stored only on Supabase and report failures as typed errors.</summary>
public sealed class SupabaseLostTicketDocumentStorageTests
{
    private const string BaseUrl = "https://project.supabase.co";
    private const string Bucket = "lost-ticket-documents";
    private readonly Guid _sessionId = Guid.NewGuid();
    private readonly Guid _documentId = Guid.NewGuid();
    private readonly RecordingHttpHandler _handler = new();

    /// <summary>Builds storage over the recording handler with Supabase configured.</summary>
    /// <param name="localDirectory">Local directory that must stay unused.</param>
    /// <param name="configured">Whether to provide a URL and service role key.</param>
    /// <param name="url">Optional URL override.</param>
    /// <returns>Storage under test.</returns>
    private SupabaseLostTicketDocumentStorage Storage(string? localDirectory = null, bool configured = true, string? url = null)
    {
        var settings = new SupabaseSessionStorageSettings
        {
            Url = configured ? url ?? BaseUrl : string.Empty,
            ServiceRoleKey = configured ? "service-role-key" : string.Empty,
            LostTicketDocumentsBucket = Bucket,
            LocalFallbackDirectory = localDirectory ?? Path.Combine(Path.GetTempPath(), $"lost_local_{Guid.NewGuid():N}")
        };
        var factory = new SingleClientFactory(new HttpClient(_handler, disposeHandler: false));
        return new SupabaseLostTicketDocumentStorage(Options.Create(settings), factory, NullLogger<SupabaseLostTicketDocumentStorage>.Instance);
    }

    /// <summary>Uploads the encrypted bytes to the bucket with upsert and octet-stream, writing nothing locally.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_PostsEncryptedBytesToBucketAndWritesNoLocalFile()
    {
        _handler.Respond(HttpStatusCode.OK, string.Empty);
        var localDirectory = Path.Combine(Path.GetTempPath(), $"lost_local_probe_{Guid.NewGuid():N}");
        var storage = Storage(localDirectory);
        var payload = new byte[] { 1, 2, 3, 4 };

        var path = await storage.UploadAsync(_sessionId, _documentId, payload);

        path.Should().Be($"{_sessionId:N}/{_documentId:N}.bin");
        var request = _handler.Requests.Single();
        request.Method.Should().Be(HttpMethod.Post);
        request.Uri.Should().Be($"{BaseUrl}/storage/v1/object/{Bucket}/{_sessionId:N}/{_documentId:N}.bin");
        request.Upsert.Should().Be("true");
        request.ContentType.Should().Be("application/octet-stream");
        request.Body.Should().Equal(payload);
        Directory.Exists(localDirectory).Should().BeFalse();
    }

    /// <summary>Reads the encrypted bytes from Supabase, including rows stored with the legacy path prefix.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Download_ReadsOnlySupabase_AndAcceptsLegacyPrefixedPath(bool legacyPrefix)
    {
        var encrypted = new byte[] { 9, 8, 7 };
        _handler.Respond(HttpStatusCode.OK, encrypted);
        var path = legacyPrefix ? $"lost-ticket-documents/{_sessionId:N}/{_documentId:N}.bin" : $"{_sessionId:N}/{_documentId:N}.bin";

        var bytes = await Storage().DownloadEncryptedAsync(path);

        bytes.Should().Equal(encrypted);
        _handler.Requests.Single().Uri.Should()
            .Be($"{BaseUrl}/storage/v1/object/authenticated/{Bucket}/{_sessionId:N}/{_documentId:N}.bin");
    }

    /// <summary>Returns null when the object is gone, so the API can answer 404.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Download_WhenObjectIsGone_ReturnsNull()
    {
        _handler.Respond(HttpStatusCode.NotFound, "not found");

        var bytes = await Storage().DownloadEncryptedAsync($"{_sessionId:N}/{_documentId:N}.bin");

        bytes.Should().BeNull();
    }

    /// <summary>Supabase answers a missing object with HTTP 400 and statusCode "404" in the body; that is still "gone".</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Download_WhenSupabaseReportsObjectNotFoundAsBadRequest_ReturnsNull()
    {
        _handler.Respond(HttpStatusCode.BadRequest, "{\"statusCode\":\"404\",\"error\":\"not_found\",\"message\":\"Object not found\"}");

        var bytes = await Storage().DownloadEncryptedAsync($"{_sessionId:N}/{_documentId:N}.bin");

        bytes.Should().BeNull();
    }

    /// <summary>A missing bucket is a setup error, so the download fails with the typed view error instead of a 404.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Download_WhenBucketIsMissing_ThrowsTypedViewError()
    {
        _handler.Respond(HttpStatusCode.BadRequest, "{\"statusCode\":\"404\",\"error\":\"Bucket not found\",\"message\":\"Bucket not found\"}");

        var act = () => Storage().DownloadEncryptedAsync($"{_sessionId:N}/{_documentId:N}.bin");

        (await act.Should().ThrowAsync<ServiceUnavailableException>())
            .Which.Message.Should().Be(SessionMessages.LostTicketDocumentViewFailed);
    }

    /// <summary>Turns a Supabase download failure into the typed view error.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Download_WhenSupabaseFails_ThrowsTypedViewError()
    {
        _handler.Respond(HttpStatusCode.InternalServerError, "boom");

        var act = () => Storage().DownloadEncryptedAsync($"{_sessionId:N}/{_documentId:N}.bin");

        (await act.Should().ThrowAsync<ServiceUnavailableException>())
            .Which.Message.Should().Be(SessionMessages.LostTicketDocumentViewFailed);
    }

    /// <summary>Turns a Supabase upload failure into the typed upload error.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WhenSupabaseFails_ThrowsTypedUploadError()
    {
        _handler.Respond(HttpStatusCode.BadRequest, "InvalidBucketName");

        var act = () => Storage().UploadAsync(_sessionId, _documentId, new byte[] { 1 });

        (await act.Should().ThrowAsync<ServiceUnavailableException>())
            .Which.Message.Should().Be(SessionMessages.LostTicketDocumentUploadFailed);
    }

    /// <summary>Turns a Supabase transport failure into the typed upload error instead of a generic 500.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WhenSupabaseCannotBeReached_ThrowsTypedUploadError()
    {
        _handler.Throw(new HttpRequestException("connection refused"));

        var act = () => Storage().UploadAsync(_sessionId, _documentId, new byte[] { 1 });

        (await act.Should().ThrowAsync<ServiceUnavailableException>())
            .Which.Message.Should().Be(SessionMessages.LostTicketDocumentUploadFailed);
    }

    /// <summary>Treats a delete of an already missing object as success.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Delete_ToleratesMissingObject()
    {
        _handler.Respond(HttpStatusCode.NotFound, "not found");

        await Storage().DeleteAsync($"lost-ticket-documents/{_sessionId:N}/{_documentId:N}.bin");

        _handler.Requests.Single().Method.Should().Be(HttpMethod.Delete);
        _handler.Requests.Single().Uri.Should().Be($"{BaseUrl}/storage/v1/object/{Bucket}/{_sessionId:N}/{_documentId:N}.bin");
    }

    /// <summary>Treats Supabase's HTTP 400 "Object not found" answer on delete as already deleted.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Delete_WhenSupabaseReportsObjectNotFoundAsBadRequest_Succeeds()
    {
        _handler.Respond(HttpStatusCode.BadRequest, "{\"statusCode\":\"404\",\"error\":\"not_found\",\"message\":\"Object not found\"}");

        var act = () => Storage().DeleteAsync($"{_sessionId:N}/{_documentId:N}.bin");

        await act.Should().NotThrowAsync();
    }

    /// <summary>A delete against a missing bucket fails with the typed delete error so the retention sweep retries it.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Delete_WhenBucketIsMissing_ThrowsTypedDeleteError()
    {
        _handler.Respond(HttpStatusCode.BadRequest, "{\"statusCode\":\"404\",\"error\":\"Bucket not found\",\"message\":\"Bucket not found\"}");

        var act = () => Storage().DeleteAsync($"{_sessionId:N}/{_documentId:N}.bin");

        (await act.Should().ThrowAsync<ServiceUnavailableException>())
            .Which.Message.Should().Be(SessionMessages.LostTicketDocumentDeleteFailed);
    }

    /// <summary>Turns a Supabase delete failure into the typed delete error.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Delete_WhenSupabaseFails_ThrowsTypedDeleteError()
    {
        _handler.Respond(HttpStatusCode.InternalServerError, "boom");

        var act = () => Storage().DeleteAsync($"{_sessionId:N}/{_documentId:N}.bin");

        (await act.Should().ThrowAsync<ServiceUnavailableException>())
            .Which.Message.Should().Be(SessionMessages.LostTicketDocumentDeleteFailed);
    }

    /// <summary>Uploads, downloads and deletes throw the not-configured error when Supabase settings are empty.</summary>
    /// <param name="operation">Operation to attempt: upload, download or delete.</param>
    /// <returns>An asynchronous test operation.</returns>
    [Theory]
    [InlineData("upload")]
    [InlineData("download")]
    [InlineData("delete")]
    public async Task WhenNotConfigured_OperationsThrowNotConfiguredError(string operation)
    {
        var storage = Storage(configured: false);
        Func<Task> act = operation switch
        {
            "upload" => () => storage.UploadAsync(_sessionId, _documentId, new byte[] { 1 }),
            "download" => () => storage.DownloadEncryptedAsync($"{_sessionId:N}/{_documentId:N}.bin"),
            _ => () => storage.DeleteAsync($"{_sessionId:N}/{_documentId:N}.bin")
        };

        (await act.Should().ThrowAsync<ServiceUnavailableException>())
            .Which.Message.Should().Be(SessionMessages.LostTicketDocumentStorageNotConfigured);
        _handler.Requests.Should().BeEmpty();
    }

    /// <summary>An unusable URL counts as unconfigured and never reaches the network.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Upload_WithInvalidUrl_ThrowsNotConfiguredError()
    {
        var act = () => Storage(url: "not-an-absolute-url").UploadAsync(_sessionId, _documentId, new byte[] { 1 });

        (await act.Should().ThrowAsync<ServiceUnavailableException>())
            .Which.Message.Should().Be(SessionMessages.LostTicketDocumentStorageNotConfigured);
        _handler.Requests.Should().BeEmpty();
    }

    /// <summary>Startup validation fails outside Development and passes in Development.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task StartupValidation_RequiresSupabaseOutsideDevelopment()
    {
        var unconfigured = new SupabaseSessionStorageSettings { Url = string.Empty, ServiceRoleKey = string.Empty };

        Action production = () => SupabaseLostTicketDocumentStorage.EnsureConfiguredOutsideDevelopment(unconfigured, isDevelopment: false);
        production.Should().Throw<InvalidOperationException>().WithMessage("*SupabaseSettings*");

        Action development = () => SupabaseLostTicketDocumentStorage.EnsureConfiguredOutsideDevelopment(unconfigured, isDevelopment: true);
        development.Should().NotThrow();

        var configured = new SupabaseSessionStorageSettings { Url = BaseUrl, ServiceRoleKey = "service-role-key" };
        Action productionConfigured = () => SupabaseLostTicketDocumentStorage.EnsureConfiguredOutsideDevelopment(configured, isDevelopment: false);
        productionConfigured.Should().NotThrow();
    }

    /// <summary>An HTTP client factory that always returns the recording client.</summary>
    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        /// <summary>Returns the recording client.</summary>
        /// <param name="name">Client name.</param>
        /// <returns>The client under test.</returns>
        public HttpClient CreateClient(string name) => client;
    }

    /// <summary>Records requests and answers with the configured status, body or exception.</summary>
    private sealed class RecordingHttpHandler : HttpMessageHandler
    {
        private HttpStatusCode _status = HttpStatusCode.OK;
        private byte[] _body = [];
        private Exception? _exception;

        /// <summary>Gets the requests sent through the handler.</summary>
        public List<RecordedRequest> Requests { get; } = [];

        /// <summary>Makes the next response return the given status and body.</summary>
        /// <param name="status">Status code.</param>
        /// <param name="body">Response body text.</param>
        public void Respond(HttpStatusCode status, string body) => (_status, _body, _exception) = (status, System.Text.Encoding.UTF8.GetBytes(body), null);

        /// <summary>Makes the next response return the given status and binary body.</summary>
        /// <param name="status">Status code.</param>
        /// <param name="body">Response body bytes.</param>
        public void Respond(HttpStatusCode status, byte[] body) => (_status, _body, _exception) = (status, body, null);

        /// <summary>Makes the next send throw instead of answering.</summary>
        /// <param name="exception">Exception to throw.</param>
        public void Throw(Exception exception) => _exception = exception;

        /// <inheritdoc/>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri?.ToString() ?? string.Empty,
                request.Headers.TryGetValues("x-upsert", out var upsert) ? upsert.Single() : null,
                request.Content?.Headers.ContentType?.MediaType, body));

            if (_exception != null)
            {
                throw _exception;
            }

            return new HttpResponseMessage(_status) { Content = new ByteArrayContent(_body) };
        }
    }

    /// <summary>A request captured by <see cref="RecordingHttpHandler"/>.</summary>
    /// <param name="Method">HTTP method.</param>
    /// <param name="Uri">Request URL.</param>
    /// <param name="Upsert">Value of the x-upsert header, when present.</param>
    /// <param name="ContentType">Request content type, when present.</param>
    /// <param name="Body">Request body bytes.</param>
    private sealed record RecordedRequest(HttpMethod Method, string Uri, string? Upsert, string? ContentType, byte[] Body)
    {
        /// <summary>Gets the request headers relevant to these tests.</summary>
        public Dictionary<string, string?> Headers => new() { ["x-upsert"] = Upsert };
    }
}
