using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Persistence;

namespace SmartParking.Identity.Infrastructure.BackgroundServices;

/// <summary>
/// Background service that periodically purges unverified user accounts
/// that have not completed email OTP verification within 24 hours.
/// </summary>
public class UnverifiedUserCleanupBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<UnverifiedUserCleanupBackgroundService> _logger;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    public UnverifiedUserCleanupBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<UnverifiedUserCleanupBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("UnverifiedUserCleanupBackgroundService started.");

        // Brief delay after application startup to let database connections initialize
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupExpiredUsersAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Error occurred while purging unverified user accounts.");
            }

            try
            {
                await Task.Delay(CheckInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("UnverifiedUserCleanupBackgroundService stopped.");
    }

    private async Task CleanupExpiredUsersAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        var cutoffTime = DateTime.UtcNow.AddHours(-24);

        var deletedCount = await dbContext.Users
            // VNeID accounts are identity-verified even when the typed email is not
            .Where(u => !u.IsEmailVerified && u.VneidSubject == null && u.CreatedAt < cutoffTime)
            .ExecuteDeleteAsync(cancellationToken);

        if (deletedCount > 0)
        {
            _logger.LogInformation(
                "Successfully deleted {Count} abandoned unverified user account(s) created prior to {CutoffTime}.",
                deletedCount, cutoffTime);
        }
    }
}
