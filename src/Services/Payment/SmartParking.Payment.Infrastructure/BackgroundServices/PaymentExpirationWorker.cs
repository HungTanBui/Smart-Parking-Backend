using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Enums;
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

    /// <summary>
    /// Creates the payment expiration worker.
    /// </summary>
    /// <param name="scopeFactory">Factory used to create a dependency injection scope for each expiration check.</param>
    /// <param name="logger">Logger used to report worker activity and failures.</param>
    public PaymentExpirationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<PaymentExpirationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Runs periodic checks for pending payment transactions that have expired.
    /// </summary>
    /// <param name="stoppingToken">Token that signals when the background service should stop.</param>
    /// <returns>A task representing the lifetime of the worker.</returns>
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

    /// <summary>
    /// Cancels any matching PayOS payment links, expires local transactions, and publishes expiration events.
    /// </summary>
    /// <param name="cancellationToken">Token used to cancel repository, PayOS, and event operations.</param>
    /// <returns>A task representing the expiration processing operation.</returns>
    internal async Task ProcessExpiredPaymentsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var publishEndpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
        var payosService = scope.ServiceProvider.GetService<IPayosService>();

        var cutoffUtc = DateTime.UtcNow.AddMinutes(-15);
        var expiredList = await repository.GetExpiredPendingTransactionsAsync(cutoffUtc, cancellationToken);

        if (expiredList.Count == 0) return;

        _logger.LogInformation("Found {Count} expired pending transactions to process.", expiredList.Count);

        foreach (var transaction in expiredList)
        {
            if (payosService != null
                && transaction.PaymentMethod == PaymentMethod.PayOs
                && long.TryParse(transaction.TransactionReference, out var orderCode)
                && orderCode > 0)
            {
                try
                {
                    await payosService.CancelPaymentLinkAsync(
                        orderCode,
                        PaymentMessages.PaymentExpiredTimeout,
                        cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    _logger.LogWarning(ex,
                        "Best-effort PayOS payment link cancellation failed for orderCode {OrderCode} (TransactionId {TransactionId}).",
                        orderCode, transaction.Id);
                }
            }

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

