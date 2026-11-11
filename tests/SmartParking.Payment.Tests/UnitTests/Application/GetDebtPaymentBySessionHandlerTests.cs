using FluentAssertions;
using Moq;
using SmartParking.Payment.Application.Features.Payments.Queries.GetDebtPaymentBySession;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class GetDebtPaymentBySessionHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly GetDebtPaymentBySessionHandler _handler;

    public GetDebtPaymentBySessionHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _handler = new GetDebtPaymentBySessionHandler(_paymentRepoMock.Object);
    }

    [Fact]
    public async Task Handle_WhenDebtTransactionExists_ShouldReturnDto()
    {
        // Arrange
        var sessionId = "SES-20261105-01";
        var transaction = PaymentTransaction.Create(
            transactionReference: "DEBT_REF_1",
            amount: 50000m,
            orderInfo: "Thanh toan no",
            paymentMethod: PaymentMethod.PayOs,
            paymentType: PaymentType.DebtSettlement,
            orderReferenceId: sessionId,
            userId: OwnerId);

        _paymentRepoMock
            .Setup(x => x.GetLatestByOrderReferenceIdAndTypeAsync(sessionId, PaymentType.DebtSettlement, It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        var result = await _handler.Handle(new GetDebtPaymentBySessionQuery(sessionId, OwnerId, false), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.OrderReferenceId.Should().Be(sessionId);
        result.PaymentType.Should().Be(PaymentType.DebtSettlement);
        result.Amount.Should().Be(50000m);
    }

    [Fact]
    public async Task Handle_WhenNotFound_ShouldReturnNull()
    {
        // Arrange
        _paymentRepoMock
            .Setup(x => x.GetLatestByOrderReferenceIdAndTypeAsync("SES-NONEXISTENT", PaymentType.DebtSettlement, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        // Act
        var result = await _handler.Handle(new GetDebtPaymentBySessionQuery("SES-NONEXISTENT", OwnerId, false), CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Handle_WhenSessionIdEmpty_ShouldReturnNull(string? invalidSessionId)
    {
        // Act
        var result = await _handler.Handle(new GetDebtPaymentBySessionQuery(invalidSessionId!, OwnerId, false), CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }
}

