using FluentAssertions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentHistory;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class PaymentQueriesTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;

    public PaymentQueriesTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
    }

    [Fact]
    public async Task GetPaymentById_WhenFound_ShouldReturnDto()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var transaction = PaymentTransaction.Create("TXN_ID_TEST", 25000m, "Test", userId: ownerId);
        _paymentRepoMock.Setup(x => x.GetByIdAsync(transaction.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var handler = new GetPaymentByIdHandler(_paymentRepoMock.Object);

        // Act
        var result = await handler.Handle(new GetPaymentByIdQuery(transaction.Id, ownerId, false), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.Id.Should().Be(transaction.Id);
        result.TransactionReference.Should().Be("TXN_ID_TEST");
    }

    [Fact]
    public async Task GetPaymentById_WhenNotFound_ShouldReturnNull()
    {
        // Arrange
        _paymentRepoMock.Setup(x => x.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        var handler = new GetPaymentByIdHandler(_paymentRepoMock.Object);

        // Act
        var result = await handler.Handle(new GetPaymentByIdQuery(Guid.NewGuid(), Guid.NewGuid(), false), CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPaymentById_ForCashCounterTransaction_ShouldAllowOnDutyStaffAndLotManager_AndHideFromOthers()
    {
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var otherStaffId = Guid.NewGuid();
        var cashTxn = PaymentTransaction.Create("CASH_TXN_1", 30000m, "Cash", PaymentMethod.Cash, PaymentType.SessionFee, lotId: lotId);

        var lotGateway = new Mock<IParkingLotGateway>();
        lotGateway.Setup(g => g.IsStaffOnDutyAsync(staffId, lotId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        lotGateway.Setup(g => g.IsStaffOnDutyAsync(otherStaffId, lotId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        lotGateway.Setup(g => g.GetLotManagerIdAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync(managerId);
        _paymentRepoMock.Setup(x => x.GetByIdAsync(cashTxn.Id, It.IsAny<CancellationToken>())).ReturnsAsync(cashTxn);

        var handler = new GetPaymentByIdHandler(_paymentRepoMock.Object, lotGateway.Object);

        (await handler.Handle(new GetPaymentByIdQuery(cashTxn.Id, staffId, IsAdmin: false, IsStaff: true), CancellationToken.None)).Should().NotBeNull();
        (await handler.Handle(new GetPaymentByIdQuery(cashTxn.Id, managerId, IsAdmin: false, IsManager: true), CancellationToken.None)).Should().NotBeNull();
        (await handler.Handle(new GetPaymentByIdQuery(cashTxn.Id, otherStaffId, IsAdmin: false, IsStaff: true), CancellationToken.None)).Should().BeNull();
        (await handler.Handle(new GetPaymentByIdQuery(cashTxn.Id, Guid.NewGuid(), IsAdmin: false), CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task GetPaymentByReference_WhenFoundByTxnRef_ShouldReturnDto()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var transaction = PaymentTransaction.Create("TXN_REF_01", 30000m, "Test", userId: ownerId);
        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_REF_01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var handler = new GetPaymentByReferenceHandler(_paymentRepoMock.Object);

        // Act
        var result = await handler.Handle(new GetPaymentByReferenceQuery("TXN_REF_01", ownerId, false), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.TransactionReference.Should().Be("TXN_REF_01");
    }

    [Fact]
    public async Task GetPaymentByReference_WhenFoundByOrderRef_ShouldReturnDto()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var transaction = PaymentTransaction.Create("TXN_REF_02", 30000m, "Test", orderReferenceId: "BOOKING_999", userId: ownerId);
        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("BOOKING_999", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);
        _paymentRepoMock.Setup(x => x.GetByOrderReferenceIdAsync("BOOKING_999", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var handler = new GetPaymentByReferenceHandler(_paymentRepoMock.Object);

        // Act
        var result = await handler.Handle(new GetPaymentByReferenceQuery("BOOKING_999", ownerId, false), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.OrderReferenceId.Should().Be("BOOKING_999");
    }

    [Fact]
    public async Task GetPaymentHistory_ShouldReturnPagedResults()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var items = new List<PaymentTransaction>
        {
            PaymentTransaction.Create("TXN_1", 20000m, "History 1", userId: userId),
            PaymentTransaction.Create("TXN_2", 40000m, "History 2", userId: userId)
        };

        _paymentRepoMock.Setup(x => x.GetByUserIdPagedAsync(userId, null, 1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync((items, 2));

        var handler = new GetPaymentHistoryHandler(_paymentRepoMock.Object);

        // Act
        var result = await handler.Handle(new GetPaymentHistoryQuery(userId, null, 1, 10), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.TotalCount.Should().Be(2);
        result.Items.Should().HaveCount(2);
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(10);
    }
}

