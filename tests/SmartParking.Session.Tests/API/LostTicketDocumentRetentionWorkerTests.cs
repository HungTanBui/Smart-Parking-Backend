using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Session.API.BackgroundServices;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Tests.API;

/// <summary>Verifies expired document cleanup.</summary>
public sealed class LostTicketDocumentRetentionWorkerTests
{
    private readonly Mock<ILostTicketDocumentRepository> _documents = new();
    private readonly Mock<ILostTicketDocumentStorage> _storage = new();
    private readonly Mock<ILogger<LostTicketDocumentRetentionWorker>> _logger = new();

    /// <summary>Builds a document row with the given expiration relative to now.</summary>
    /// <param name="expiresInDays">Days from now until expiration; negative means already expired.</param>
    /// <returns>The document row.</returns>
    private static LostTicketDocument Document(int expiresInDays) =>
        LostTicketDocument.Create(Guid.NewGuid(), Guid.NewGuid(), $"session/{Guid.NewGuid():N}.bin", "image/jpeg", 1, "00", "key",
            Guid.NewGuid(), DateTime.UtcNow.AddDays(-40), DateTime.UtcNow.AddDays(expiresInDays));

    /// <summary>Builds a worker over the mocked repository and storage.</summary>
    /// <param name="timeProvider">Optional clock used for expiration and scheduling.</param>
    /// <returns>The worker.</returns>
    private LostTicketDocumentRetentionWorker Worker() =>
        new(BuildProvider().GetRequiredService<IServiceScopeFactory>(), _logger.Object);

    /// <summary>Deletes only expired objects and marks their rows deleted.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task RunOnce_DeletesExpiredDocumentsAndMarksRowsDeleted()
    {
        var expired = Document(-10);
        var retained = Document(20);
        _documents.Setup(x => x.GetExpiredAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { expired });
        _documents.Setup(x => x.MarkDeletedAsync(expired, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Callback<LostTicketDocument, DateTime, CancellationToken>((document, deletedAt, _) => document.MarkDeleted(deletedAt))
            .Returns(Task.CompletedTask);

        await Worker().RunOnceAsync();

        _storage.Verify(x => x.DeleteAsync(expired.ObjectPath, It.IsAny<CancellationToken>()), Times.Once);
        _storage.Verify(x => x.DeleteAsync(retained.ObjectPath, It.IsAny<CancellationToken>()), Times.Never);
        expired.DeletedAtUtc.Should().NotBeNull();
        retained.DeletedAtUtc.Should().BeNull();
    }

    /// <summary>Keeps sweeping after one failing delete, marks the others deleted, and logs both counts with their ids.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task RunOnce_WhenOneDeleteFails_ContinuesAndLogsCounts()
    {
        var failing = Document(-10);
        var firstOk = Document(-8);
        var secondOk = Document(-5);
        _documents.Setup(x => x.GetExpiredAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { failing, firstOk, secondOk });
        _documents.Setup(x => x.MarkDeletedAsync(It.IsAny<LostTicketDocument>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Callback<LostTicketDocument, DateTime, CancellationToken>((document, deletedAt, _) => document.MarkDeleted(deletedAt))
            .Returns(Task.CompletedTask);
        _storage.Setup(x => x.DeleteAsync(failing.ObjectPath, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("Xóa thất bại."));

        await Worker().RunOnceAsync();

        failing.DeletedAtUtc.Should().BeNull();
        firstOk.DeletedAtUtc.Should().NotBeNull();
        secondOk.DeletedAtUtc.Should().NotBeNull();
        _documents.Verify(x => x.MarkDeletedAsync(failing, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        _logger.Verify(x => x.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((value, _) => value.ToString()!.Contains(failing.Id.ToString())),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        _logger.Verify(x => x.Log(
            LogLevel.Information,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((value, _) =>
                value.ToString()!.Contains("DeletedCount=2") &&
                value.ToString()!.Contains("FailedCount=1") &&
                value.ToString()!.Contains(failing.Id.ToString()) &&
                value.ToString()!.Contains(firstOk.Id.ToString())),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    /// <summary>Does not log a sweep summary when nothing has expired.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task RunOnce_WithNothingExpired_LogsNoSummary()
    {
        _documents.Setup(x => x.GetExpiredAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<LostTicketDocument>());

        await Worker().RunOnceAsync();

        _storage.Verify(x => x.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _logger.Verify(x => x.Log(LogLevel.Information, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }

    /// <summary>The first sweep happens after the short initial delay rather than after a full hour.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task Execute_RunsFirstSweepAfterInitialDelay()
    {
        _documents.Setup(x => x.GetExpiredAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<LostTicketDocument>());
        using var worker = new LostTicketDocumentRetentionWorker(
            BuildProvider().GetRequiredService<IServiceScopeFactory>(), _logger.Object)
        {
            InitialDelay = TimeSpan.FromMilliseconds(50)
        };
        worker.InitialDelay.Should().BeLessThan(TimeSpan.FromHours(1));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await worker.StartAsync(cancellation.Token);
        var sweepStarted = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < sweepStarted && !_documents.Invocations.Any(x => x.Method.Name == nameof(ILostTicketDocumentRepository.GetExpiredAsync)))
        {
            await Task.Delay(20, CancellationToken.None);
        }

        await worker.StopAsync(CancellationToken.None);

        _documents.Verify(x => x.GetExpiredAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    /// <summary>Builds the service provider exposing the mocked repository and storage.</summary>
    /// <returns>The provider.</returns>
    private ServiceProvider BuildProvider() => new ServiceCollection()
        .AddSingleton(_documents.Object)
        .AddSingleton(_storage.Object)
        .BuildServiceProvider();
}
