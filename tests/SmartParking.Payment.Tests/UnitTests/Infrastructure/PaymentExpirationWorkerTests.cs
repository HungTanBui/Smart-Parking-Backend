using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MassTransit;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure.BackgroundServices;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class PaymentExpirationWorkerTests
{
    [Fact]
    public async Task ProcessExpiredPaymentsAsync_PayOsTransaction_CancelsLinkAndPublishesExpiration()
    {
        const long orderCode = 123456789;
        var transaction = CreateTransaction(orderCode.ToString(), PaymentMethod.PayOs);
        var harness = new WorkerHarness(transaction, registerPayos: true);
        harness.PayOS
            .Setup(service => service.CancelPaymentLinkAsync(orderCode, PaymentMessages.PaymentExpiredTimeout, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PayosPaymentLinkInfo)null!);

        await harness.Worker.ProcessExpiredPaymentsAsync(CancellationToken.None);

        harness.PayOS.Verify(
            service => service.CancelPaymentLinkAsync(orderCode, PaymentMessages.PaymentExpiredTimeout, It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal(PaymentStatus.Expired, transaction.Status);
        harness.Publish.Verify(
            endpoint => endpoint.Publish(It.Is<PaymentExpiredEvent>(evt => evt.PaymentId == transaction.Id), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData(PaymentMethod.Vnpay, "123456789")]
    [InlineData(PaymentMethod.PayOs, "PAYOS_123456789")]
    public async Task ProcessExpiredPaymentsAsync_NonPayOsOrNonNumericReference_DoesNotCancelLink(
        PaymentMethod paymentMethod,
        string transactionReference)
    {
        var transaction = CreateTransaction(transactionReference, paymentMethod);
        var harness = new WorkerHarness(transaction, registerPayos: true);

        await harness.Worker.ProcessExpiredPaymentsAsync(CancellationToken.None);

        harness.PayOS.Verify(
            service => service.CancelPaymentLinkAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Equal(PaymentStatus.Expired, transaction.Status);
    }

    [Fact]
    public async Task ProcessExpiredPaymentsAsync_PayOsCancellationThrows_LogsWarningAndStillSavesExpiration()
    {
        await AssertPayosFailureStillExpiresAsync(new InvalidOperationException("PayOS unavailable."));
    }

    [Fact]
    public async Task ProcessExpiredPaymentsAsync_PayOsCancellationTimesOutWithoutCancellation_LogsWarningAndStillSavesExpiration()
    {
        await AssertPayosFailureStillExpiresAsync(new TaskCanceledException("PayOS request timed out."));
    }

    [Fact]
    public async Task ProcessExpiredPaymentsAsync_PayosServiceMissing_StillExpiresTransaction()
    {
        var transaction = CreateTransaction("123456789", PaymentMethod.PayOs);
        var harness = new WorkerHarness(transaction, registerPayos: false);

        await harness.Worker.ProcessExpiredPaymentsAsync(CancellationToken.None);

        Assert.Equal(PaymentStatus.Expired, transaction.Status);
        harness.UnitOfWork.Verify(unit => unit.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static async Task AssertPayosFailureStillExpiresAsync(Exception failure)
    {
        var transaction = CreateTransaction("123456789", PaymentMethod.PayOs);
        var laterTransaction = CreateTransaction("VNPAY_987654321", PaymentMethod.Vnpay);
        var harness = new WorkerHarness(transaction, registerPayos: true, laterTransaction);
        harness.PayOS
            .Setup(service => service.CancelPaymentLinkAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);

        await harness.Worker.ProcessExpiredPaymentsAsync(CancellationToken.None);

        Assert.Equal(PaymentStatus.Expired, transaction.Status);
        Assert.Equal(PaymentStatus.Expired, laterTransaction.Status);
        Assert.Contains(harness.Logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Exception == failure);
        harness.UnitOfWork.Verify(unit => unit.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        harness.Publish.Verify(
            endpoint => endpoint.Publish(It.IsAny<PaymentExpiredEvent>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    private static PaymentTransaction CreateTransaction(string reference, PaymentMethod paymentMethod) =>
        PaymentTransaction.Create(reference, 5000m, "Test payment", paymentMethod);

    private sealed class WorkerHarness
    {
        public WorkerHarness(PaymentTransaction transaction, bool registerPayos, PaymentTransaction? laterTransaction = null)
        {
            Repository.Setup(repository => repository.GetExpiredPendingTransactionsAsync(
                    It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(laterTransaction == null ? new[] { transaction } : new[] { transaction, laterTransaction });
            UnitOfWork.Setup(unit => unit.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
            var services = new ServiceCollection()
                .AddSingleton(Repository.Object)
                .AddSingleton(UnitOfWork.Object)
                .AddSingleton(Publish.Object);
            if (registerPayos)
            {
                services.AddSingleton(PayOS.Object);
            }

            Worker = new PaymentExpirationWorker(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), Logger);
        }

        public Mock<IPaymentRepository> Repository { get; } = new();
        public Mock<IUnitOfWork> UnitOfWork { get; } = new();
        public Mock<IPublishEndpoint> Publish { get; } = new();
        public Mock<IPayosService> PayOS { get; } = new();
        public RecordingLogger<PaymentExpirationWorker> Logger { get; } = new();
        public PaymentExpirationWorker Worker { get; }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, exception));
        }
    }
}
