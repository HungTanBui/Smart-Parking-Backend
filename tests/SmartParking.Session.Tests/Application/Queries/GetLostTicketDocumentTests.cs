using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Queries.GetLostTicketDocument;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Infrastructure.Security;

namespace SmartParking.Session.Tests.Application.Queries;

/// <summary>Verifies access to retained lost-ticket images.</summary>
public sealed class GetLostTicketDocumentTests
{
    private readonly Mock<ILostTicketDocumentRepository> _documents = new();
    private readonly Mock<ILostTicketDocumentStorage> _storage = new();
    private readonly Mock<ILogger<GetLostTicketDocumentQueryHandler>> _logger = new();
    private readonly AesGcmLostTicketDocumentProtector _protector;
    private readonly byte[] _plain = [0xff, 0xd8, 0xff, 1, 2];
    private readonly Guid _sessionId = Guid.NewGuid();
    private readonly Guid _documentId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly string _keyId = "test-key";

    /// <summary>Creates the test protector using a newly generated key.</summary>
    public GetLostTicketDocumentTests()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["LostTicketDocuments:ActiveKeyId"] = _keyId,
            ["LostTicketDocuments:Keys:test-key"] = Convert.ToBase64String(key)
        }).Build();
        _protector = new AesGcmLostTicketDocumentProtector(config);
    }

    /// <summary>Builds a query handler from the test dependencies.</summary>
    /// <returns>A query handler.</returns>
    private GetLostTicketDocumentQueryHandler Handler() => new(_documents.Object, _storage.Object, _protector, _logger.Object);

    /// <summary>Returns an eligible metadata record.</summary>
    /// <returns>A document record.</returns>
    private LostTicketDocument Document() => LostTicketDocument.Create(_documentId, _sessionId, "private/path.bin", "image/jpeg",
        _plain.Length, Convert.ToHexString(SHA256.HashData(_plain)), _keyId, _userId, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(10));

    /// <summary>Returns decrypted image bytes for a valid document and writes an audit record.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task GetDocument_ReturnsDecryptedBytesAndLogsViewer()
    {
        _documents.Setup(x => x.GetViewableAsync(_sessionId, _documentId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(Document());
        _storage.Setup(x => x.DownloadEncryptedAsync("private/path.bin", It.IsAny<CancellationToken>())).ReturnsAsync(_protector.Encrypt(_plain));

        var result = await Handler().Handle(new(_sessionId, _documentId, _userId, "Staff"), default);

        result.Bytes.Should().Equal(_plain);
        result.ContentType.Should().Be("image/jpeg");
        _logger.Verify(x => x.Log(LogLevel.Information, It.IsAny<EventId>(), It.Is<It.IsAnyType>((value, _) => value.ToString()!.Contains("Lost ticket document viewed.")),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    /// <summary>Returns 404 when the requested document is expired, deleted, or belongs to another session.</summary>
    /// <param name="scenario">Why the document cannot be viewed.</param>
    /// <returns>An asynchronous test operation.</returns>
    [Theory]
    [InlineData("expired")]
    [InlineData("deleted")]
    [InlineData("wrong-session")]
    public async Task GetDocument_WhenUnavailable_ReturnsNotFound(string scenario)
    {
        var requestedSession = _sessionId;
        var requestedDocument = _documentId;
        var item = scenario == "wrong-session"
            ? LostTicketDocument.Create(requestedDocument, Guid.NewGuid(), "private/path.bin", "image/jpeg", 1, "00", _keyId, _userId, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1))
            : scenario == "expired"
                ? LostTicketDocument.Create(requestedDocument, requestedSession, "private/path.bin", "image/jpeg", 1, "00", _keyId, _userId, DateTime.UtcNow.AddDays(-2), DateTime.UtcNow.AddDays(-1))
                : LostTicketDocument.Create(requestedDocument, requestedSession, "private/path.bin", "image/jpeg", 1, "00", _keyId, _userId, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1));
        if (scenario == "deleted") item.MarkDeleted(DateTime.UtcNow);
        _documents.Setup(x => x.GetViewableAsync(requestedSession, requestedDocument, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid sessionId, Guid documentId, DateTime now, CancellationToken _) =>
                item.SessionId == sessionId && item.Id == documentId && item.DeletedAtUtc == null && item.ExpiresAtUtc > now ? item : null);
        _documents.Setup(x => x.GetViewableAsync(requestedSession, requestedDocument, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync((LostTicketDocument?)null);
        var act = () => Handler().Handle(new(requestedSession, requestedDocument, _userId, "Staff"), default);
        await act.Should().ThrowAsync<NotFoundException>();
        _storage.Verify(x => x.DownloadEncryptedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
