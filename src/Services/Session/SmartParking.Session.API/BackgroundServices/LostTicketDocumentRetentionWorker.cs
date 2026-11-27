using SmartParking.Session.Application.Common.Interfaces;

namespace SmartParking.Session.API.BackgroundServices;

/// <summary>Deletes expired encrypted lost-ticket objects and marks their records deleted.</summary>
/// <param name="scopeFactory">Creates a dependency injection scope per retention sweep.</param><param name="logger">Worker error logger.</param>
public sealed class LostTicketDocumentRetentionWorker(IServiceScopeFactory scopeFactory, ILogger<LostTicketDocumentRetentionWorker> logger) : BackgroundService
{
    /// <summary>Runs the retention sweep once an hour.</summary>
    /// <param name="stoppingToken">Application shutdown token.</param>
    /// <returns>Asynchronous worker lifetime.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Lost-ticket document retention sweep failed."); }
        }
    }

    /// <summary>Deletes all expired objects and marks their metadata as deleted.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Asynchronous sweep operation.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var documents = scope.ServiceProvider.GetRequiredService<ILostTicketDocumentRepository>();
        var storage = scope.ServiceProvider.GetRequiredService<ILostTicketDocumentStorage>();
        var expired = await documents.GetExpiredAsync(DateTime.UtcNow, cancellationToken);
        foreach (var document in expired)
        {
            await storage.DeleteAsync(document.ObjectPath, cancellationToken);
            await documents.MarkDeletedAsync(document, DateTime.UtcNow, cancellationToken);
        }
    }
}
