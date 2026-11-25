using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Tests.UnitTests.TestDoubles;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class ProcessPayosWebhookHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IPayosService> _payosServiceMock;
    private readonly Mock<ILogger<ProcessPayosWebhookHandler>> _loggerMock;
    private readonly ProcessPayosWebhookHandler _handler;

    public ProcessPayosWebhookHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _payosServiceMock = new Mock<IPayosService>();
        _loggerMock = new Mock<ILogger<ProcessPayosWebhookHandler>>();

        _handler = new ProcessPayosWebhookHandler(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _payosServiceMock.Object,
            CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock),
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_WithValidSuccessfulWebhook_ShouldCompleteTransaction()
    {
        // Arrange
        const long orderCode = 1730000000001;
        const int amount = 30000;
        var transaction = PaymentTransaction.Create(
            transactionReference: orderCode.ToString(),
            amount: amount,
            orderInfo: "Do xe Q1",
            paymentMethod: PaymentMethod.PayOs);

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync(orderCode.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var webhookData = new PayosWebhookData(
            OrderCode: orderCode,
            Amount: amount,
            Description: "Do xe Q1",
            AccountNumber: "0987654321",
            Reference: "REF9999",
            TransactionDateTime: "2026-11-04 10:00:00",
            Currency: "VND",
            PaymentLinkId: "link_999",
            Code: "00",
            Desc: "Thanh toan thanh cong");

        var payload = new PayosWebhookPayload(
            Code: "00",
            Desc: "success",
            Data: webhookData,
            Signature: "valid_hmac_sig");

        _payosServiceMock.Setup(x => x.VerifyWebhookDataAsync(payload, It.IsAny<CancellationToken>()))
            .ReturnsAsync(webhookData);

        // Act
        var result = await _handler.Handle(new ProcessPayosWebhookCommand(payload), CancellationToken.None);

        // Assert
        result.Success.Should().BeTrue();
        transaction.Status.Should().Be(PaymentStatus.Completed);
        transaction.VnpayResponseCode.Should().Be("00");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithInvalidSignature_ShouldThrowBadRequestException()
    {
        // Arrange
        var payload = new PayosWebhookPayload(
            Code: "00",
            Desc: "success",
            Data: null,
            Signature: "invalid_signature");

        _payosServiceMock.Setup(x => x.VerifyWebhookDataAsync(payload, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Invalid signature"));

        // Act
        var act = async () => await _handler.Handle(new ProcessPayosWebhookCommand(payload), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenAlreadyCompleted_ShouldReturnIdempotently()
    {
        // Arrange
        const long orderCode = 1730000000002;
        var transaction = PaymentTransaction.Create(
            transactionReference: orderCode.ToString(),
            amount: 25000,
            orderInfo: "Do xe Q1",
            paymentMethod: PaymentMethod.PayOs);
        transaction.MarkAsCompleted("link_1", "098", "REF", "VietQR", "00", DateTime.UtcNow);

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync(orderCode.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var webhookData = new PayosWebhookData(
            OrderCode: orderCode,
            Amount: 25000,
            Description: "Do xe Q1",
            AccountNumber: "098",
            Reference: "REF",
            TransactionDateTime: null,
            Currency: "VND",
            PaymentLinkId: "link_1",
            Code: "00",
            Desc: "Success");

        var payload = new PayosWebhookPayload("00", "success", webhookData, "valid_sig");

        _payosServiceMock.Setup(x => x.VerifyWebhookDataAsync(payload, It.IsAny<CancellationToken>()))
            .ReturnsAsync(webhookData);

        // Act
        var result = await _handler.Handle(new ProcessPayosWebhookCommand(payload), CancellationToken.None);

        // Assert
        result.Success.Should().BeTrue();
        result.Message.Should().Contain("already confirmed");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}

