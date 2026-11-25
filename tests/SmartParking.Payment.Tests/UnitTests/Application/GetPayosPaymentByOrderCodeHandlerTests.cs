using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Tests.UnitTests.TestDoubles;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class GetPayosPaymentByOrderCodeHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IPayosService> _payosServiceMock;
    private readonly Mock<ILogger<GetPayosPaymentByOrderCodeHandler>> _loggerMock;
    private readonly GetPayosPaymentByOrderCodeHandler _handler;

    public GetPayosPaymentByOrderCodeHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _payosServiceMock = new Mock<IPayosService>();
        _loggerMock = new Mock<ILogger<GetPayosPaymentByOrderCodeHandler>>();

        _handler = new GetPayosPaymentByOrderCodeHandler(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _payosServiceMock.Object,
            CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock),
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_WhenTransactionPendingAndPayosPaid_ShouldUpdateToCompleted()
    {
        // Arrange
        const long orderCode = 1730000000003;
        var ownerId = Guid.NewGuid();
        var transaction = PaymentTransaction.Create(
            transactionReference: orderCode.ToString(),
            amount: 35000,
            orderInfo: "Do xe",
            paymentMethod: PaymentMethod.PayOs,
            userId: ownerId);

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync(orderCode.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var payosInfo = new PayosPaymentLinkInfo(
            Id: "pl_123",
            OrderCode: orderCode,
            Amount: 35000,
            AmountPaid: 35000,
            AmountRemaining: 0,
            Status: "PAID",
            CreatedAt: "2026-11-04T10:00:00Z",
            CanceledAt: null,
            CancellationReason: null);

        _payosServiceMock.Setup(x => x.GetPaymentLinkInformationAsync(orderCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payosInfo);

        // Act
        var result = await _handler.Handle(new GetPayosPaymentByOrderCodeQuery(orderCode, ownerId, false), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.Status.Should().Be(PaymentStatus.Completed);
        transaction.Status.Should().Be(PaymentStatus.Completed);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenOrderNotFound_ShouldReturnNull()
    {
        // Arrange
        const long orderCode = 9999999999;
        _paymentRepoMock.Setup(x => x.GetByReferenceAsync(orderCode.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        // Act
        var result = await _handler.Handle(new GetPayosPaymentByOrderCodeQuery(orderCode, Guid.NewGuid(), false), CancellationToken.None);

        // Assert
        result.Should().BeNull();
        _payosServiceMock.Verify(x => x.GetPaymentLinkInformationAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}

