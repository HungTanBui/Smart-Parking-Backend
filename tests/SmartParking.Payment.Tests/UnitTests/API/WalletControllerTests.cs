using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Wallet.Commands.ChangeWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.SetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;
using SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.UpdateWalletSettings;
using SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletByUserId;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletQr;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletTransactions;
using SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.Tests.UnitTests.API;

public class WalletControllerTests
{
    private readonly Mock<ISender> _senderMock;
    private readonly WalletController _controller;
    private readonly Guid _userId = Guid.NewGuid();

    public WalletControllerTests()
    {
        _senderMock = new Mock<ISender>();
        _controller = new WalletController(_senderMock.Object, NullLogger<WalletController>.Instance);

        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("127.0.0.1");

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString()),
            new Claim("sub", _userId.ToString())
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        httpContext.User = new ClaimsPrincipal(identity);

        _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
    }

    [Fact]
    public async Task GetWallet_ShouldReturn200OkWithWalletDto()
    {
        // Arrange
        var walletDto = new WalletDto(Guid.NewGuid(), 100000m, "VND", "Active", false, 50000m, 1000000m, 5000000m, 0m, false, DateTime.UtcNow);
        _senderMock.Setup(s => s.Send(It.Is<GetWalletByUserIdQuery>(q => q.UserId == _userId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(walletDto);

        // Act
        var result = await _controller.GetWallet(CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<WalletDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data!.Balance.Should().Be(100000m);
    }

    [Fact]
    public async Task GetTransactions_ShouldReturn200OkWithPaginatedResult()
    {
        // Arrange
        var pagedResult = new PagedWalletTransactionsDto(
            Items: new List<WalletTransactionDto>
            {
                new(Guid.NewGuid(), "Topup", 50000m, 0m, 50000m, "Completed", "Topup via VNPay", null, null, null, null, DateTime.UtcNow)
            },
            TotalCount: 1,
            Page: 1,
            PageSize: 20,
            TotalPages: 1);

        _senderMock.Setup(s => s.Send(It.IsAny<GetWalletTransactionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        // Act
        var result = await _controller.GetTransactions(1, 20, null, CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<PagedWalletTransactionsDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data!.TotalCount.Should().Be(1);
    }

    [Fact]
    public async Task TopupWallet_ShouldReturn201CreatedWithTopupResponse()
    {
        // Arrange
        var request = new TopupWalletRequest
        {
            Amount = 100000m,
            PaymentMethod = "Vnpay",
            ReturnUrl = "http://localhost/return"
        };
        var topupResponse = new TopupWalletResponseDto(Guid.NewGuid(), "Vnpay", 100000m, null, "https://vnpay.vn/pay", "Pending");

        _senderMock.Setup(s => s.Send(It.IsAny<TopupWalletCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(topupResponse);

        // Act
        var result = await _controller.TopupWallet(request, CancellationToken.None);

        // Assert
        var objectResult = result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        var apiResponse = objectResult.Value as ApiResponse<TopupWalletResponseDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data!.PaymentUrl.Should().Be("https://vnpay.vn/pay");
    }

    [Fact]
    public async Task WithdrawWallet_ShouldReturn201CreatedWithWithdrawResponse()
    {
        // Arrange
        var request = new WithdrawWalletRequest
        {
            Amount = 50000m,
            BankName = "Vietcombank",
            BankAccountNumber = "12345678",
            BankAccountHolder = "NGUYEN VAN A",
            Pin = "123456",
            Note = "Rut tien"
        };
        var withdrawResponse = new WithdrawWalletResponseDto(Guid.NewGuid(), 50000m, 50000m, "Vietcombank", "12345678", "NGUYEN VAN A", "Completed", DateTime.UtcNow);

        _senderMock.Setup(s => s.Send(It.IsAny<WithdrawWalletCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(withdrawResponse);

        // Act
        var result = await _controller.WithdrawWallet(request, CancellationToken.None);

        // Assert
        var objectResult = result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        var apiResponse = objectResult.Value as ApiResponse<WithdrawWalletResponseDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data!.RemainingBalance.Should().Be(50000m);
    }

    [Fact]
    public async Task SetWalletPin_ShouldReturn201Created()
    {
        // Arrange
        var request = new SetWalletPinRequest
        {
            Pin = "123456",
            ConfirmPin = "123456"
        };

        _senderMock.Setup(s => s.Send(It.IsAny<SetWalletPinCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _controller.SetWalletPin(request, CancellationToken.None);

        // Assert
        var objectResult = result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        var apiResponse = objectResult.Value as ApiResponse<object?>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
    }

    [Fact]
    public async Task ChangeWalletPin_ShouldReturn200Ok()
    {
        // Arrange
        var request = new ChangeWalletPinRequest
        {
            OldPin = "123456",
            NewPin = "654321",
            ConfirmNewPin = "654321"
        };

        _senderMock.Setup(s => s.Send(It.IsAny<ChangeWalletPinCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _controller.ChangeWalletPin(request, CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<object?>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
    }

    [Fact]
    public async Task TransferWallet_ShouldReturn201CreatedWithTransferResponse()
    {
        // Arrange
        var receiverUserId = Guid.NewGuid();
        var request = new TransferWalletRequest
        {
            ReceiverUserId = receiverUserId,
            Amount = 50000m,
            Pin = "123456",
            Note = "Chuyen tien an trua"
        };
        var transferResponse = new TransferWalletResponseDto(Guid.NewGuid(), receiverUserId, 50000m, 150000m, "Completed", DateTime.UtcNow);

        _senderMock.Setup(s => s.Send(It.IsAny<TransferWalletCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transferResponse);

        // Act
        var result = await _controller.TransferWallet(request, CancellationToken.None);

        // Assert
        var objectResult = result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        var apiResponse = objectResult.Value as ApiResponse<TransferWalletResponseDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data!.ReceiverUserId.Should().Be(receiverUserId);
        apiResponse.Data!.RemainingBalance.Should().Be(150000m);
    }

    [Fact]
    public async Task PayBooking_ShouldReturn201CreatedWithPaymentResponse()
    {
        // Arrange
        var bookingId = Guid.NewGuid();
        var request = new PayBookingWithWalletRequest
        {
            BookingId = bookingId,
            Note = "Thanh toan"
        };
        var payResponse = new PayBookingWithWalletResponseDto(Guid.NewGuid(), bookingId, "BK-001", 30000m, 70000m, "Completed", DateTime.UtcNow);

        _senderMock.Setup(s => s.Send(It.IsAny<PayBookingWithWalletCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(payResponse);

        // Act
        var result = await _controller.PayBookingWithWallet(request, CancellationToken.None);

        // Assert
        var objectResult = result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        var apiResponse = objectResult.Value as ApiResponse<PayBookingWithWalletResponseDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data!.AmountPaid.Should().Be(30000m);
    }

    [Fact]
    public async Task ForgotWalletPin_ShouldReturn201Created()
    {
        // Arrange
        var request = new ForgotWalletPinRequest
        {
            Channel = "Email",
            Destination = "user@example.com"
        };
        var forgotResponse = new ForgotWalletPinResponseDto("Email", "u***@example.com", 600);

        _senderMock.Setup(s => s.Send(It.IsAny<ForgotWalletPinCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(forgotResponse);

        // Act
        var result = await _controller.ForgotWalletPin(request, CancellationToken.None);

        // Assert
        var objectResult = result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        var apiResponse = objectResult.Value as ApiResponse<ForgotWalletPinResponseDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data!.SentTo.Should().Be("u***@example.com");
    }

    [Fact]
    public async Task ResetWalletPin_ShouldReturn200Ok()
    {
        // Arrange
        var request = new ResetWalletPinRequest
        {
            Otp = "123456",
            NewPin = "654321",
            ConfirmNewPin = "654321"
        };

        _senderMock.Setup(s => s.Send(It.IsAny<ResetWalletPinCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var result = await _controller.ResetWalletPin(request, CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<object?>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateWalletSettings_ShouldReturn200OkWithWalletDto()
    {
        // Arrange
        var request = new UpdateWalletSettingsRequest
        {
            LowBalanceAlertThreshold = 30000m,
            PinFreePaymentLimit = 500000m,
            DailySpendingLimit = 2000000m
        };
        var walletDto = new WalletDto(Guid.NewGuid(), 100000m, "VND", "Active", true, 30000m, 500000m, 2000000m, 0m, false, DateTime.UtcNow);

        _senderMock.Setup(s => s.Send(It.IsAny<UpdateWalletSettingsCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(walletDto);

        // Act
        var result = await _controller.UpdateWalletSettings(request, CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<WalletDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data!.LowBalanceAlertThreshold.Should().Be(30000m);
        apiResponse.Data!.PinFreePaymentLimit.Should().Be(500000m);
        apiResponse.Data!.DailySpendingLimit.Should().Be(2000000m);
    }

    [Fact]
    public async Task ToggleWalletLock_ShouldReturn200OkWithWalletDto()
    {
        // Arrange
        var request = new ToggleWalletLockRequest
        {
            Lock = true,
            Reason = "Tạm khóa theo yêu cầu"
        };
        var walletDto = new WalletDto(Guid.NewGuid(), 100000m, "VND", "Locked", true, 50000m, 1000000m, 5000000m, 0m, false, DateTime.UtcNow);

        _senderMock.Setup(s => s.Send(It.IsAny<ToggleWalletLockCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(walletDto);

        // Act
        var result = await _controller.ToggleWalletLock(request, CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<WalletDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data!.Status.Should().Be("Locked");
    }

    [Fact]
    public async Task GetWalletQr_ShouldReturn200OkWithWalletQrDto()
    {
        // Arrange
        var qrDto = new WalletQrDto(Guid.NewGuid(), _userId, "Nguyen Van A", "1234 5678 9012 3456", "SPACEIN:WALLET:test", "https://api.qrserver.com/test");

        _senderMock.Setup(s => s.Send(It.Is<GetWalletQrQuery>(q => q.UserId == _userId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(qrDto);

        // Act
        var result = await _controller.GetWalletQr(CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<WalletQrDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data!.QrData.Should().Be("SPACEIN:WALLET:test");
    }

    [Fact]
    public async Task LookupRecipientByPhone_ShouldReturn200OkWithRecipientDto()
    {
        // Arrange
        var recipientDto = new WalletRecipientDto(Guid.NewGuid(), "Tran Thi B", "098****321", "0987654321", true);

        _senderMock.Setup(s => s.Send(It.IsAny<LookupWalletRecipientQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(recipientDto);

        // Act
        var result = await _controller.LookupRecipientByPhone("0987654321", CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<WalletRecipientDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data!.FullName.Should().Be("Tran Thi B");
    }

    [Fact]
    public async Task ResolveRecipientQr_ShouldReturn200OkWithRecipientDto()
    {
        // Arrange
        var request = new ResolveQrRequest { QrData = "SPACEIN:WALLET:sample" };
        var recipientDto = new WalletRecipientDto(Guid.NewGuid(), "Le Van C", "093****333", "0933333333", true);

        _senderMock.Setup(s => s.Send(It.IsAny<LookupWalletRecipientQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(recipientDto);

        // Act
        var result = await _controller.ResolveRecipientQr(request, CancellationToken.None);

        // Assert
        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        okResult!.StatusCode.Should().Be(StatusCodes.Status200OK);

        var apiResponse = okResult.Value as ApiResponse<WalletRecipientDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data!.FullName.Should().Be("Le Van C");
    }

    [Fact]
    public async Task TransferWallet_WithPhone_ShouldReturn201Created()
    {
        // Arrange
        var request = new TransferWalletRequest
        {
            ReceiverPhone = "0987654321",
            Amount = 50000m,
            Pin = "123456",
            Note = "Chuyen tien qua so dien thoai"
        };
        var receiverUserId = Guid.NewGuid();
        var transferResponse = new TransferWalletResponseDto(Guid.NewGuid(), receiverUserId, 50000m, 150000m, "Completed", DateTime.UtcNow);

        _senderMock.Setup(s => s.Send(It.IsAny<TransferWalletCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transferResponse);

        // Act
        var result = await _controller.TransferWallet(request, CancellationToken.None);

        // Assert
        var objectResult = result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status201Created);

        var apiResponse = objectResult.Value as ApiResponse<TransferWalletResponseDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data!.ReceiverUserId.Should().Be(receiverUserId);
    }
}
