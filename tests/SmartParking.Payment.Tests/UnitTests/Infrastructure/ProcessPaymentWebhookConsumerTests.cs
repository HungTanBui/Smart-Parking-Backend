using System.Text.Json;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
using SmartParking.Payment.Infrastructure.Consumers;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class ProcessPaymentWebhookConsumerTests
{
    private readonly Mock<ISender> _senderMock;
    private readonly ProcessPaymentWebhookConsumer _consumer;

    public ProcessPaymentWebhookConsumerTests()
    {
        _senderMock = new Mock<ISender>();
        _consumer = new ProcessPaymentWebhookConsumer(
            _senderMock.Object,
            NullLogger<ProcessPaymentWebhookConsumer>.Instance);
    }

    [Fact]
    public async Task Consume_PayosSuccessWebhook_ShouldNotRepublishPaymentSucceededEvent()
    {
        // Arrange
        var orderCode = 123456789L;
        var payload = new PayosWebhookPayload(
            Code: "00",
            Desc: "Success",
            Data: new PayosWebhookData(
                OrderCode: orderCode,
                Amount: 50000,
                Description: "Fee",
                AccountNumber: "123456",
                Reference: "REF123",
                TransactionDateTime: "2026-11-05 20:00:00",
                Currency: "VND",
                PaymentLinkId: "LINK_123",
                Code: "00",
                Desc: "Success"),
            Signature: "valid-sig");

        var message = new ProcessPaymentWebhookMessage("PayOs", JsonSerializer.Serialize(payload), DateTime.UtcNow);

        var contextMock = new Mock<ConsumeContext<ProcessPaymentWebhookMessage>>();
        contextMock.SetupGet(x => x.Message).Returns(message);
        contextMock.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);

        _senderMock
            .Setup(x => x.Send(It.IsAny<ProcessPayosWebhookCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayosWebhookResponseDto(true, "Success"));

        // Act
        await _consumer.Consume(contextMock.Object);

        // Assert
        _senderMock.Verify(x => x.Send(It.IsAny<ProcessPayosWebhookCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        contextMock.Verify(x => x.Publish(It.Is<PaymentSucceededEvent>(e =>
            e.TransactionReference == orderCode.ToString() &&
            e.OrderReferenceId == "SES-100" &&
            e.Amount == 50000m), It.IsAny<CancellationToken>()), Times.Never, "PaymentCompletionService publishes once, filtered by payment type (F1)");
    }

    [Fact]
    public async Task Consume_VnpaySuccessIpn_ShouldNotRepublishPaymentSucceededEvent()
    {
        // Arrange
        var txnRef = "VNP_20261105_999";
        var queryParams = new Dictionary<string, string>
        {
            { "vnp_TxnRef", txnRef },
            { "vnp_ResponseCode", "00" },
            { "vnp_Amount", "5000000" }
        };

        var message = new ProcessPaymentWebhookMessage("Vnpay", JsonSerializer.Serialize(queryParams), DateTime.UtcNow);

        var contextMock = new Mock<ConsumeContext<ProcessPaymentWebhookMessage>>();
        contextMock.SetupGet(x => x.Message).Returns(message);
        contextMock.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);

        _senderMock
            .Setup(x => x.Send(It.IsAny<ProcessVnpayIpnCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VnpayIpnResponseDto("00", "Confirm Success"));

        // Act
        await _consumer.Consume(contextMock.Object);

        // Assert
        _senderMock.Verify(x => x.Send(It.IsAny<ProcessVnpayIpnCommand>(), It.IsAny<CancellationToken>()), Times.Once);
        contextMock.Verify(x => x.Publish(It.Is<PaymentSucceededEvent>(e =>
            e.TransactionReference == txnRef &&
            e.OrderReferenceId == "SES-200" &&
            e.Amount == 50000m), It.IsAny<CancellationToken>()), Times.Never, "PaymentCompletionService publishes once, filtered by payment type (F1)");
    }
}
