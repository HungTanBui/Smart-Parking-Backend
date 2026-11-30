using SmartParking.Session.Application.Common.Interfaces;

namespace SmartParking.Session.API.BackgroundServices;

/// <summary>Deletes expired encrypted lost-ticket objects and marks their records deleted.</summary>
/// <param name="scopeFactory">Creates a dependency injection scope per retention sweep.</param><param name="logger">Worker error and sweep summary logger.</param><param name="timeProvider">Clock used for expiration checks and sweep scheduling.</param>
public sealed class LostTicketDocumentRetentionWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<LostTicketDocumentRetentionWorker> logger,
    TimeProvider? timeProvider = null) : BackgroundService
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    /// <summary>Gets the delay before the first sweep, so documents expired at startup are removed without waiting an hour.</summary>
    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets the delay between sweeps after the first one.</summary>
    public TimeSpan SweepInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Runs the first sweep shortly after startup, then one sweep every interval.</summary>
    /// <param name="stoppingToken">Application shutdown token.</param>
    /// <returns>Asynchronous worker lifetime.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = InitialDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, _time, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "Lost-ticket document retention sweep failed."); }

            delay = SweepInterval;
        }
    }

    /// <summary>Deletes all expired objects and marks their metadata as deleted, continuing after individual failures.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Asynchronous sweep operation.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var documents = scope.ServiceProvider.GetRequiredService<ILostTicketDocumentRepository>();
        var storage = scope.ServiceProvider.GetRequiredService<ILostTicketDocumentStorage>();
        var now = _time.GetUtcNow().UtcDateTime;
        var expired = await documents.GetExpiredAsync(now, cancellationToken);
        if (expired.Count == 0)
        {
            return;
        }

        var deletedIds = new List<Guid>(expired.Count);
        var failedIds = new List<Guid>(expired.Count);
        foreach (var document in expired)
        {
            try
            {
                await storage.DeleteAsync(document.ObjectPath, cancellationToken);
                await documents.MarkDeletedAsync(document, _time.GetUtcNow().UtcDateTime, cancellationToken);
                deletedIds.Add(document.Id);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                failedIds.Add(document.Id);
                logger.LogWarning(ex, "Could not delete expired lost-ticket document; it stays for the next sweep. SessionId={SessionId} DocumentId={DocumentId}",
                    document.SessionId, document.Id);
            }
        }

        logger.LogInformation("Lost-ticket document retention sweep finished. DeletedCount={DeletedCount} FailedCount={FailedCount} DeletedDocumentIds={DeletedDocumentIds} FailedDocumentIds={FailedDocumentIds}",
            deletedIds.Count, failedIds.Count, string.Join(",", deletedIds), string.Join(",", failedIds));
    }
}
