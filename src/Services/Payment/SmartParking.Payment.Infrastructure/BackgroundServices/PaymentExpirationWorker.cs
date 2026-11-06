using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Infrastructure.BackgroundServices;

/// <summary>
/// Background worker that periodically scans for pending payment transactions older than 15 minutes
/// and transitions them to EXPIRED status, publishing PaymentExpiredEvent.
/// </summary>
public class PaymentExpirationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PaymentExpirationWorker> _logger;
    private readonly TimeSpan _period = TimeSpan.FromSeconds(60);

    public PaymentExpirationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<PaymentExpirationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("PaymentExpirationWorker started with period {Period}s.", _period.TotalSeconds);
        using var timer = new PeriodicTimer(_period);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessExpiredPaymentsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during payment expiration check.");
            }
        }

        _logger.LogInformation("PaymentExpirationWorker stopped.");
    }

    private async Task ProcessExpiredPaymentsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var publishEndpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();

        var cutoffUtc = DateTime.UtcNow.AddMinutes(-15);
        var expiredList = await repository.GetExpiredPendingTransactionsAsync(cutoffUtc, cancellationToken);

        if (expiredList.Count == 0) return;

        _logger.LogInformation("Found {Count} expired pending transactions to process.", expiredList.Count);

        foreach (var transaction in expiredList)
        {
            transaction.MarkAsExpired(PaymentMessages.PaymentExpiredTimeout);
            repository.Update(transaction);

            await publishEndpoint.Publish(new PaymentExpiredEvent(
                PaymentId: transaction.Id,
                TransactionReference: transaction.TransactionReference,
                OrderReferenceId: transaction.OrderReferenceId,
                ExpiredAtUtc: DateTime.UtcNow), cancellationToken);

            _logger.LogInformation("Transaction {TxnRef} transitioned from PENDING to EXPIRED.", transaction.TransactionReference);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

