using System.Security.Claims;
using FluentAssertions;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateDebtPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.CreatePayosPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;
using SmartParking.Payment.Application.Features.Payments.Queries.GetDebtPaymentBySession;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentHistory;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.Tests.UnitTests.API;

public class PaymentsControllerTests
{
    private readonly Mock<ISender> _senderMock;
    private readonly Mock<IPublishEndpoint> _publishEndpointMock;
    private readonly PaymentsController _controller;

    public PaymentsControllerTests()
    {
        _senderMock = new Mock<ISender>();
        _publishEndpointMock = new Mock<IPublishEndpoint>();
        _controller = new PaymentsController(_senderMock.Object, _publishEndpointMock.Object, NullLogger<PaymentsController>.Instance);

        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("127.0.0.1");
        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
    }

    [Fact]
    public async Task CreateVnpayPaymentUrl_ShouldReturnOkWithResponse()
    {
        // Arrange
        var request = new CreateVnpayPaymentRequest
        {
            Amount = 50000m,
            OrderInfo = "Parking check out"
        };

        var responseDto = new CreatePaymentUrlResponseDto(
            PaymentId: Guid.NewGuid(),
            TransactionReference: "TXN_123",
            PaymentUrl: "https://sandbox.vnpayment.vn/test",
            Amount: 50000m,
            OrderInfo: "Parking check out");

        _senderMock.Setup(x => x.Send(It.IsAny<CreateVnpayPaymentUrlCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(responseDto);

        // Act
        var actionResult = await _controller.CreateVnpayPaymentUrl(request, CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<CreatePaymentUrlResponseDto>;
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Data!.PaymentUrl.Should().Be("https://sandbox.vnpayment.vn/test");
        envelope.Message.Should().Be(PaymentMessages.PaymentUrlCreatedSuccess);
    }

    [Fact]
    public async Task ProcessVnpayIpn_ShouldReturnIpnResponseDirectly()
    {
        // Arrange
        var ipnDto = new VnpayIpnResponseDto("00", "Confirm Success");
        _senderMock.Setup(x => x.Send(It.IsAny<ProcessVnpayIpnCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ipnDto);

        // Act
        var actionResult = await _controller.ProcessVnpayIpn(CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var result = okResult!.Value as VnpayIpnResponseDto;
        result.Should().NotBeNull();
        result!.RspCode.Should().Be("00");
    }

    [Fact]
    public async Task ProcessVnpayReturn_WhenResultNull_ShouldThrowBadRequestException()
    {
        // Arrange
        _senderMock.Setup(x => x.Send(It.IsAny<ProcessVnpayReturnCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransactionDto?)null);

        // Act
        var act = async () => await _controller.ProcessVnpayReturn(CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.VnpaySignatureInvalid);
    }

    [Fact]
    public async Task ProcessVnpayReturn_WhenResultValid_ShouldReturnOk()
    {
        // Arrange
        var transactionDto = new PaymentTransactionDto(
            Id: Guid.NewGuid(),
            TransactionReference: "TXN_RET_123",
            OrderReferenceId: "BOOKING_1",
            UserId: Guid.NewGuid(),
            Amount: 30000m,
            PaymentMethod: PaymentMethod.Vnpay,
            PaymentType: PaymentType.SessionFee,
            Status: PaymentStatus.Completed,
            OrderInfo: "Return check",
            VnpayTransactionNo: "123456",
            BankCode: "NCB",
            BankTranNo: "B123",
            CardType: "ATM",
            VnpayResponseCode: "00",
            PayDate: DateTime.UtcNow,
            FailureReason: null,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: DateTime.UtcNow);

        _senderMock.Setup(x => x.Send(It.IsAny<ProcessVnpayReturnCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactionDto);

        // Act
        var actionResult = await _controller.ProcessVnpayReturn(CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<PaymentTransactionDto>;
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Data!.Status.Should().Be(PaymentStatus.Completed);
    }

    [Fact]
    public async Task CreatePayosPaymentUrl_ShouldReturnOkWithResponse()
    {
        // Arrange
        var request = new CreatePayosPaymentRequest
        {
            Amount = 45000m,
            OrderInfo = "PayOS booking deposit",
            OrderReferenceId = "BOOK_PAYOS_1"
        };

        var responseDto = new CreatePayosPaymentUrlResponseDto(
            PaymentId: Guid.NewGuid(),
            OrderCode: 1730000000005,
            TransactionReference: "1730000000005",
            PaymentUrl: "https://pay.payos.vn/web/test-order",
            QrCode: "00020101021238...",
            Amount: 45000m,
            OrderInfo: "PayOS booking deposit",
            PaymentLinkId: "link_payos_1");

        _senderMock.Setup(x => x.Send(It.IsAny<CreatePayosPaymentUrlCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(responseDto);

        // Act
        var actionResult = await _controller.CreatePayosPaymentUrl(request, CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<CreatePayosPaymentUrlResponseDto>;
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Data!.PaymentUrl.Should().Be("https://pay.payos.vn/web/test-order");
        envelope.Message.Should().Be(PaymentMessages.PayosUrlCreatedSuccess);
    }

    [Fact]
    public async Task ProcessPayosWebhook_ShouldReturnOkWithAcknowledgment()
    {
        // Arrange
        var payload = new PayosWebhookPayload(
            Code: "00",
            Desc: "success",
            Data: new PayosWebhookData(
                OrderCode: 1730000000006,
                Amount: 20000,
                Description: "Parking test",
                AccountNumber: "123",
                Reference: "REF1",
                TransactionDateTime: "2026-11-04",
                Currency: "VND",
                PaymentLinkId: "link_1",
                Code: "00",
                Desc: "Success"),
            Signature: "valid_sig");

        var responseDto = new PayosWebhookResponseDto(true, PaymentMessages.PayosWebhookSuccess);

        _senderMock.Setup(x => x.Send(It.IsAny<ProcessPayosWebhookCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(responseDto);

        // Act
        var actionResult = await _controller.ProcessPayosWebhook(payload, CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var result = okResult!.Value as PayosWebhookResponseDto;
        result.Should().NotBeNull();
        result!.Success.Should().BeTrue();
    }

    [Fact]
    public async Task GetPayosPaymentStatus_WhenFound_ShouldReturnOk()
    {
        // Arrange
        const long orderCode = 1730000000007;
        var transactionDto = new PaymentTransactionDto(
            Id: Guid.NewGuid(),
            TransactionReference: orderCode.ToString(),
            OrderReferenceId: "BOOKING_2",
            UserId: Guid.NewGuid(),
            Amount: 25000m,
            PaymentMethod: PaymentMethod.PayOs,
            PaymentType: PaymentType.SessionFee,
            Status: PaymentStatus.Completed,
            OrderInfo: "PayOS status query",
            VnpayTransactionNo: "pl_1",
            BankCode: "VietQR",
            BankTranNo: orderCode.ToString(),
            CardType: "VietQR",
            VnpayResponseCode: "00",
            PayDate: DateTime.UtcNow,
            FailureReason: null,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: DateTime.UtcNow);

        _senderMock.Setup(x => x.Send(It.IsAny<GetPayosPaymentByOrderCodeQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactionDto);

        // Act
        var actionResult = await _controller.GetPayosPaymentStatus(orderCode, CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<PaymentTransactionDto>;
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Data!.Status.Should().Be(PaymentStatus.Completed);
    }

    [Fact]
    public async Task GetPayosPaymentStatus_WhenNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        _senderMock.Setup(x => x.Send(It.IsAny<GetPayosPaymentByOrderCodeQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransactionDto?)null);

        // Act
        var act = async () => await _controller.GetPayosPaymentStatus(999999999999, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<NotFoundException>();
        ex.Which.Message.Should().Be(PaymentMessages.PaymentNotFound);
    }

    [Fact]
    public async Task GetPaymentById_WhenFound_ShouldReturnOk()
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var transactionDto = new PaymentTransactionDto(
            Id: paymentId,
            TransactionReference: "TXN_FOUND",
            OrderReferenceId: null,
            UserId: null,
            Amount: 10000m,
            PaymentMethod: PaymentMethod.Vnpay,
            PaymentType: PaymentType.SessionFee,
            Status: PaymentStatus.Pending,
            OrderInfo: "Pending test",
            VnpayTransactionNo: null,
            BankCode: null,
            BankTranNo: null,
            CardType: null,
            VnpayResponseCode: null,
            PayDate: null,
            FailureReason: null,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: null);

        _senderMock.Setup(x => x.Send(It.IsAny<GetPaymentByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactionDto);

        // Act
        var actionResult = await _controller.GetPaymentById(paymentId, CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<PaymentTransactionDto>;
        envelope.Should().NotBeNull();
        envelope!.Data!.Id.Should().Be(paymentId);
    }

    [Fact]
    public async Task GetPaymentById_WhenNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        _senderMock.Setup(x => x.Send(It.IsAny<GetPaymentByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransactionDto?)null);

        // Act
        var act = async () => await _controller.GetPaymentById(Guid.NewGuid(), CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<NotFoundException>();
        ex.Which.Message.Should().Be(PaymentMessages.PaymentNotFound);
    }

    [Fact]
    public async Task GetPaymentByReference_WhenFound_ShouldReturnOk()
    {
        // Arrange
        var transactionDto = new PaymentTransactionDto(
            Id: Guid.NewGuid(),
            TransactionReference: "TXN_REF_OK",
            OrderReferenceId: null,
            UserId: null,
            Amount: 15000m,
            PaymentMethod: PaymentMethod.Vnpay,
            PaymentType: PaymentType.SessionFee,
            Status: PaymentStatus.Completed,
            OrderInfo: "Test",
            VnpayTransactionNo: null,
            BankCode: null,
            BankTranNo: null,
            CardType: null,
            VnpayResponseCode: null,
            PayDate: null,
            FailureReason: null,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: null);

        _senderMock.Setup(x => x.Send(It.IsAny<GetPaymentByReferenceQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactionDto);

        // Act
        var actionResult = await _controller.GetPaymentByReference("TXN_REF_OK", CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<PaymentTransactionDto>;
        envelope.Should().NotBeNull();
        envelope!.Data!.TransactionReference.Should().Be("TXN_REF_OK");
    }

    [Fact]
    public async Task GetPaymentByReference_WhenNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        _senderMock.Setup(x => x.Send(It.IsAny<GetPaymentByReferenceQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransactionDto?)null);

        // Act
        var act = async () => await _controller.GetPaymentByReference("TXN_UNKNOWN", CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<NotFoundException>();
        ex.Which.Message.Should().Be(PaymentMessages.PaymentNotFound);
    }

    [Fact]
    public async Task GetPaymentHistory_WhenUserUnauthenticated_ShouldThrowUnauthorizedException()
    {
        // Act (User is not set in context)
        var act = async () => await _controller.GetPaymentHistory(null, 1, 10, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<UnauthorizedException>();
        ex.Which.Message.Should().Be(PaymentMessages.UnauthorizedAccess);
    }

    [Fact]
    public async Task GetPaymentHistory_WhenUserAuthenticated_ShouldReturnPagedHistory()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);

        var pagedDto = new PagedPaymentHistoryDto(
            Items: new List<PaymentTransactionDto>(),
            TotalCount: 0,
            Page: 1,
            PageSize: 10);

        _senderMock.Setup(x => x.Send(It.IsAny<GetPaymentHistoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedDto);

        // Act
        var actionResult = await _controller.GetPaymentHistory(null, 1, 10, CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<PagedPaymentHistoryDto>;
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Message.Should().Be(PaymentMessages.PaymentHistoryRetrievedSuccess);
    }

    [Fact]
    public async Task GetPaymentHistory_WithPageNumberAlias_ShouldUsePageNumber()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);

        var pagedDto = new PagedPaymentHistoryDto(
            Items: new List<PaymentTransactionDto>(),
            TotalCount: 30,
            Page: 2,
            PageSize: 10,
            TotalPages: 3);

        _senderMock.Setup(x => x.Send(It.Is<GetPaymentHistoryQuery>(q => q.Page == 2), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedDto);

        // Act
        var actionResult = await _controller.GetPaymentHistory(null, 1, 10, pageNumber: 2, cancellationToken: CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<PagedPaymentHistoryDto>;
        envelope.Should().NotBeNull();
        envelope!.Data!.TotalPages.Should().Be(3);
        envelope.Data.PageNumber.Should().Be(2);
    }

    [Fact]
    public async Task CreateDebtPaymentUrl_ShouldReturnOkWithResponse()
    {
        // Arrange
        var request = new CreateDebtPaymentRequest
        {
            SessionId = "SES-20261105-01",
            LicensePlate = "51A-123.45",
            Amount = 50000m,
            PaymentMethod = PaymentMethod.PayOs
        };

        var responseDto = new CreateDebtPaymentUrlResponseDto(
            PaymentId: Guid.NewGuid(),
            TransactionReference: "DEBT_REF_1",
            PaymentUrl: "https://pay.payos.vn/123",
            QrCode: "qr-data",
            OrderCode: 123456L,
            Amount: 50000m,
            SessionId: "SES-20261105-01",
            PaymentMethod: PaymentMethod.PayOs);

        _senderMock.Setup(x => x.Send(It.IsAny<CreateDebtPaymentUrlCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(responseDto);

        // Act
        var actionResult = await _controller.CreateDebtPaymentUrl(request, CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<CreateDebtPaymentUrlResponseDto>;
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Message.Should().Be(PaymentMessages.DebtPaymentUrlCreatedSuccess);
        envelope.Data!.SessionId.Should().Be("SES-20261105-01");
        envelope.Data.PaymentUrl.Should().Be("https://pay.payos.vn/123");
    }

    [Fact]
    public async Task GetDebtPaymentBySession_WhenFound_ShouldReturnOk()
    {
        // Arrange
        var transactionDto = new PaymentTransactionDto(
            Id: Guid.NewGuid(),
            TransactionReference: "DEBT_REF_1",
            OrderReferenceId: "SES-20261105-01",
            UserId: null,
            Amount: 50000m,
            PaymentMethod: PaymentMethod.PayOs,
            PaymentType: PaymentType.DebtSettlement,
            Status: PaymentStatus.Success,
            OrderInfo: "Thanh toan no",
            VnpayTransactionNo: null,
            BankCode: null,
            BankTranNo: null,
            CardType: null,
            VnpayResponseCode: null,
            PayDate: DateTime.UtcNow,
            FailureReason: null,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: null);

        _senderMock.Setup(x => x.Send(It.Is<GetDebtPaymentBySessionQuery>(q => q.SessionId == "SES-20261105-01"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactionDto);

        // Act
        var actionResult = await _controller.GetDebtPaymentBySession("SES-20261105-01", CancellationToken.None);

        // Assert
        var okResult = actionResult as OkObjectResult;
        okResult.Should().NotBeNull();
        var envelope = okResult!.Value as ApiResponse<PaymentTransactionDto>;
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Message.Should().Be(PaymentMessages.DebtPaymentRetrievedSuccess);
        envelope.Data!.OrderReferenceId.Should().Be("SES-20261105-01");
    }

    [Fact]
    public async Task GetDebtPaymentBySession_WhenNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        _senderMock.Setup(x => x.Send(It.IsAny<GetDebtPaymentBySessionQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransactionDto?)null);

        // Act
        var act = async () => await _controller.GetDebtPaymentBySession("SES-NONEXISTENT", CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<NotFoundException>();
        ex.Which.Message.Should().Be(PaymentMessages.DebtPaymentNotFound);
        ex.Which.ErrorCode.Should().Be(ErrorCodes.DebtPaymentNotFound);
    }
}
