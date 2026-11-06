using System.Text.Json;
using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure.Consumers;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class ProcessPaymentWebhookFaultConsumerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly ProcessPaymentWebhookFaultConsumer _faultConsumer;

    public ProcessPaymentWebhookFaultConsumerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();

        _faultConsumer = new ProcessPaymentWebhookFaultConsumer(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<ProcessPaymentWebhookFaultConsumer>.Instance);
    }

    [Fact]
    public async Task Consume_WhenPersistentNetworkFaultOccurs_ShouldTransitionStatusToCanceledAndPublishEvent()
    {
        // Arrange
        var orderCode = 987654321L;
        var payload = new PayosWebhookPayload(
            Code: "00",
            Desc: "Success",
            Data: new PayosWebhookData(
                OrderCode: orderCode,
                Amount: 30000,
                Description: "Fee",
                AccountNumber: "123",
                Reference: "REF",
                TransactionDateTime: "2026-11-05",
                Currency: "VND",
                PaymentLinkId: "LINK",
                Code: "00",
                Desc: "Success"),
            Signature: "sig");

        var originalMsg = new ProcessPaymentWebhookMessage("PayOs", JsonSerializer.Serialize(payload), DateTime.UtcNow);

        var faultMock = new Mock<Fault<ProcessPaymentWebhookMessage>>();
        faultMock.SetupGet(x => x.Message).Returns(originalMsg);
        faultMock.SetupGet(x => x.Exceptions).Returns(new[]
        {
            new ExceptionInfoImpl("System.Net.Sockets.SocketException: Connection timed out")
        });

        var contextMock = new Mock<ConsumeContext<Fault<ProcessPaymentWebhookMessage>>>();
        contextMock.SetupGet(x => x.Message).Returns(faultMock.Object);
        contextMock.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);

        var transaction = PaymentTransaction.Create(
            transactionReference: orderCode.ToString(),
            amount: 30000m,
            orderInfo: "Fee",
            paymentMethod: PaymentMethod.PayOs,
            paymentType: PaymentType.SessionFee,
            orderReferenceId: "SES-300");

        // Transaction is currently Pending
        transaction.Status.Should().Be(PaymentStatus.Pending);

        _paymentRepoMock
            .Setup(x => x.GetByReferenceAsync(orderCode.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        await _faultConsumer.Consume(contextMock.Object);

        // Assert - The transaction MUST be Canceled, NOT left as Pending!
        transaction.Status.Should().Be(PaymentStatus.Canceled);
        transaction.RetryCount.Should().Be(3);
        transaction.FailureReason.Should().Contain("Hủy do mất kết nối mạng sau 3 lần thử lại");

        _paymentRepoMock.Verify(x => x.Update(transaction), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        contextMock.Verify(x => x.Publish(It.Is<PaymentCancelledEvent>(e =>
            e.TransactionReference == orderCode.ToString() &&
            e.OrderReferenceId == "SES-300"), It.IsAny<CancellationToken>()), Times.Once);
    }

    private class ExceptionInfoImpl : ExceptionInfo
    {
        public ExceptionInfoImpl(string message)
        {
            Message = message;
            ExceptionType = "SocketException";
            StackTrace = "at System.Net.Sockets...";
            Source = "System.Net.Sockets";
        }

        public string ExceptionType { get; }
        public ExceptionInfo? InnerException => null;
        public string StackTrace { get; }
        public string Message { get; }
        public string Source { get; }
        public IDictionary<string, object>? Data => null;
    }
}
