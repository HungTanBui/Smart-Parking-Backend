using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.API.BackgroundServices;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Tests.API;

/// <summary>Verifies expired document cleanup.</summary>
public sealed class LostTicketDocumentRetentionWorkerTests
{
    /// <summary>Deletes only expired objects and marks their rows deleted.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task RunOnce_DeletesExpiredDocumentsAndMarksRowsDeleted()
    {
        var expired = LostTicketDocument.Create(Guid.NewGuid(), Guid.NewGuid(), "old.bin", "image/jpeg", 1, "00", "key", Guid.NewGuid(),
            DateTime.UtcNow.AddDays(-40), DateTime.UtcNow.AddDays(-10));
        var retained = LostTicketDocument.Create(Guid.NewGuid(), Guid.NewGuid(), "new.bin", "image/png", 1, "00", "key", Guid.NewGuid(),
            DateTime.UtcNow, DateTime.UtcNow.AddDays(20));
        var docs = new Mock<ILostTicketDocumentRepository>();
        var storage = new Mock<ILostTicketDocumentStorage>();
        docs.Setup(x => x.GetExpiredAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { expired });
        docs.Setup(x => x.MarkDeletedAsync(expired, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Callback<LostTicketDocument, DateTime, CancellationToken>((document, deletedAt, _) => document.MarkDeleted(deletedAt))
            .Returns(Task.CompletedTask);
        var provider = new ServiceCollection()
            .AddSingleton(docs.Object)
            .AddSingleton(storage.Object)
            .BuildServiceProvider();
        using var worker = new LostTicketDocumentRetentionWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<LostTicketDocumentRetentionWorker>.Instance);

        await worker.RunOnceAsync();

        storage.Verify(x => x.DeleteAsync("old.bin", It.IsAny<CancellationToken>()), Times.Once);
        storage.Verify(x => x.DeleteAsync("new.bin", It.IsAny<CancellationToken>()), Times.Never);
        expired.DeletedAtUtc.Should().NotBeNull();
        retained.DeletedAtUtc.Should().BeNull();
    }
}
