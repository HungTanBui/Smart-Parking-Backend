using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Queries.ListLostTicketDocuments;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Queries;

/// <summary>Verifies the photo list of a lost-ticket session, its availability flags and its audit line.</summary>
public sealed class ListLostTicketDocumentsTests
{
    private static readonly DateTime NowUtc = new(2026, 11, 29, 3, 0, 0, DateTimeKind.Utc);
    private readonly Mock<ILostTicketDocumentRepository> _documents = new();
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<ILogger<ListLostTicketDocumentsQueryHandler>> _logger = new();
    private readonly Guid _sessionId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    /// <summary>Creates the handler with the frozen clock and test mocks.</summary>
    /// <returns>The query handler.</returns>
    private ListLostTicketDocumentsQueryHandler Handler() =>
        new(_documents.Object, _sessions.Object, new FixedTimeProvider(NowUtc), _logger.Object);

    /// <summary>Makes the session exist.</summary>
    private void SessionExists() =>
        _sessions.Setup(x => x.GetByIdAsync(_sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSession.CreateCheckIn(_sessionId, Guid.NewGuid(), Guid.NewGuid(), "A01", "51A12345",
                "entry.jpg", null, 95, true, SessionPricingSnapshot.Default));

    /// <summary>Creates a document row uploaded at the given time.</summary>
    /// <param name="uploadedAtUtc">Upload time.</param>
    /// <param name="expiresAtUtc">Expiration time.</param>
    /// <param name="deleted">Whether retention has removed the photo.</param>
    /// <returns>The document entity.</returns>
    private LostTicketDocument Document(DateTime uploadedAtUtc, DateTime expiresAtUtc, bool deleted = false)
    {
        var document = LostTicketDocument.Create(Guid.NewGuid(), _sessionId, "private/path.bin", "image/jpeg",
            4096, "00", "test-key", _userId, uploadedAtUtc, expiresAtUtc);
        if (deleted) document.MarkDeleted(uploadedAtUtc.AddMinutes(1));
        return document;
    }

    /// <summary>Photos come back in upload order and only deleted or expired ones are flagged unavailable.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Handle_ReturnsPhotosInUploadOrderWithAvailability()
    {
        SessionExists();
        var deleted = Document(NowUtc.AddHours(-3), NowUtc.AddDays(10), deleted: true);
        var expired = Document(NowUtc.AddHours(-2), NowUtc.AddMinutes(-1));
        var available = Document(NowUtc.AddHours(-1), NowUtc.AddDays(10));
        _documents.Setup(x => x.GetBySessionAsync(_sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LostTicketDocument> { deleted, expired, available });

        var items = await Handler().Handle(new ListLostTicketDocumentsQuery(_sessionId, _userId, "Staff"), default);

        items.Select(x => x.Id).Should().Equal(deleted.Id, expired.Id, available.Id);
        items.Select(x => x.IsAvailable).Should().Equal(false, false, true);
        items.Select(x => x.SizeBytes).Should().Equal(4096, 4096, 4096);
        items.Select(x => x.UploadedByUserId).Should().OnlyContain(id => id == _userId);
        items.Select(x => x.ExpiresAtUtc).Should().Equal(deleted.ExpiresAtUtc, expired.ExpiresAtUtc, available.ExpiresAtUtc);
    }

    /// <summary>A session without photos yields an empty list and still writes the audit line.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Handle_SessionWithoutPhotos_ReturnsEmptyListAndLogsTheRequest()
    {
        SessionExists();
        _documents.Setup(x => x.GetBySessionAsync(_sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<LostTicketDocument>());

        var items = await Handler().Handle(new ListLostTicketDocumentsQuery(_sessionId, _userId, "Manager"), default);

        items.Should().BeEmpty();
        _logger.Verify(x => x.Log(LogLevel.Information, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((value, _) => value.ToString()!.Contains("Lost ticket documents listed.") && value.ToString()!.Contains("Count=0")),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    /// <summary>An unknown session gives 404 and no photo lookup happens.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Handle_UnknownSession_ThrowsNotFound()
    {
        _sessions.Setup(x => x.GetByIdAsync(_sessionId, It.IsAny<CancellationToken>())).ReturnsAsync((ParkingSession?)null);

        var act = () => Handler().Handle(new ListLostTicketDocumentsQuery(_sessionId, _userId, "Admin"), default);

        await act.Should().ThrowAsync<NotFoundException>();
        _documents.Verify(x => x.GetBySessionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>The audit line records who listed the photos of which session and how many were returned.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Handle_WritesAuditLineWithUserRoleSessionAndCount()
    {
        SessionExists();
        _documents.Setup(x => x.GetBySessionAsync(_sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LostTicketDocument> { Document(NowUtc.AddHours(-1), NowUtc.AddDays(10)) });

        await Handler().Handle(new ListLostTicketDocumentsQuery(_sessionId, _userId, "Staff"), default);

        _logger.Verify(x => x.Log(LogLevel.Information, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((value, _) =>
                value.ToString()!.Contains(_userId.ToString()) &&
                value.ToString()!.Contains(_sessionId.ToString()) &&
                value.ToString()!.Contains("Role=Staff") &&
                value.ToString()!.Contains("Count=1")),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
