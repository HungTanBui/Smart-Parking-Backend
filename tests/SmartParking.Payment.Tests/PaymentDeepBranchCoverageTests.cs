using System.Net;
using System.Net.Security;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.API.Controllers.Base;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.API.Grpc;
using SmartParking.Payment.API.Middlewares;
using SmartParking.Payment.API.RateLimiting;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Shared.Contracts.Errors;
using SmartParking.Payment.Application.Common.Validation;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateDebtPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;
using SmartParking.Payment.Application.Features.Payments.Queries.GetDebtPaymentBySession;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentHistory;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;
using SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;
using SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletQr;
using SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;
using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure.Configuration;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests;

public class PaymentDeepBranchCoverageTests
{
    private class TestApiController : ApiControllerBase
    {
        public TestApiController() : base() { }
        public TestApiController(ISender sender) : base(sender) { }

        public Guid? PublicGetUserId() => GetUserId();
        public string? PublicGetUserName() => GetUserName();
        public string? PublicGetUserRole() => GetUserRole();
        public bool PublicIsAdmin() => IsAdmin();
        public bool PublicIsStaff() => IsStaff();
        public bool PublicIsManager() => IsManager();
        public void PublicEnsureAdmin() => EnsureAdmin();
        public Task PublicEnsureCanViewPaymentAsync(Guid paymentId, CancellationToken ct) => EnsureCanViewPaymentAsync(paymentId, ct);
    }

    [Fact]
    public async Task ApiControllerBase_ShouldCoverAllClaimsAndBranches()
    {
        var mockSender = new Mock<ISender>();
        var controller = new TestApiController(mockSender.Object);

        // 1. Unauthenticated / No claims
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        Assert.Null(controller.PublicGetUserId());
        Assert.Null(controller.PublicGetUserName());
        Assert.Null(controller.PublicGetUserRole());
        Assert.False(controller.PublicIsAdmin());
        Assert.False(controller.PublicIsStaff());
        Assert.False(controller.PublicIsManager());
        Assert.Throws<ForbiddenException>(() => controller.PublicEnsureAdmin());

        // 2. User claims with invalid guid
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "invalid-guid")], "TestAuth");
        httpContext.User = new ClaimsPrincipal(identity);
        Assert.Null(controller.PublicGetUserId());

        // 3. User claims with "sub"
        var uid = Guid.NewGuid();
        identity = new ClaimsIdentity([
            new Claim("sub", uid.ToString()),
            new Claim("name", "John Doe"),
            new Claim("role", "Admin")
        ], "TestAuth");
        httpContext.User = new ClaimsPrincipal(identity);

        Assert.Equal(uid, controller.PublicGetUserId());
        Assert.Equal("John Doe", controller.PublicGetUserName());
        Assert.Equal("Admin", controller.PublicGetUserRole());
        Assert.True(controller.PublicIsAdmin());
        controller.PublicEnsureAdmin();

        // 4. User claims with "userId", ClaimTypes.GivenName, Staff role
        identity = new ClaimsIdentity([
            new Claim("userId", uid.ToString()),
            new Claim(ClaimTypes.GivenName, "Jane"),
            new Claim(ClaimTypes.Role, "Staff")
        ], "TestAuth");
        httpContext.User = new ClaimsPrincipal(identity);

        Assert.Equal(uid, controller.PublicGetUserId());
        Assert.Equal("Jane", controller.PublicGetUserName());
        Assert.True(controller.PublicIsStaff());
        Assert.False(controller.PublicIsAdmin());

        // 5. Manager role via ClaimTypes.Role
        identity = new ClaimsIdentity([
            new Claim("userId", uid.ToString()),
            new Claim("role", "Manager")
        ], "TestAuth");
        httpContext.User = new ClaimsPrincipal(identity);
        Assert.True(controller.PublicIsManager());

        // 6. EnsureCanViewPaymentAsync - not found throws
        mockSender.Setup(s => s.Send(It.IsAny<GetPaymentByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransactionDto?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => controller.PublicEnsureCanViewPaymentAsync(Guid.NewGuid(), CancellationToken.None));

        // 7. EnsureCanViewPaymentAsync - found succeeds
        var txn = PaymentTransaction.Create("TXN123", 50000m, "Order", PaymentMethod.Vnpay, PaymentType.SessionFee, "ORD1", uid);
        var sampleDto = PaymentTransactionDto.FromEntity(txn);

        mockSender.Setup(s => s.Send(It.IsAny<GetPaymentByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sampleDto);

        await controller.PublicEnsureCanViewPaymentAsync(Guid.NewGuid(), CancellationToken.None);

        // 8. Parameterless constructor with RequestServices
        var services = new ServiceCollection();
        services.AddSingleton(mockSender.Object);
        var sp = services.BuildServiceProvider();
        var controller2 = new TestApiController();
        controller2.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { RequestServices = sp }
        };
        await controller2.PublicEnsureCanViewPaymentAsync(Guid.NewGuid(), CancellationToken.None);
    }

    [Fact]
    public async Task WalletController_UnauthenticatedCalls_ShouldThrowUnauthorized()
    {
        var mockSender = new Mock<ISender>();
        var logger = NullLogger<WalletController>.Instance;
        var controller = new WalletController(mockSender.Object);
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };

        var ct = CancellationToken.None;

        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.GetWallet(ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.GetTransactions(1, 20, null, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.TopupWallet(new TopupWalletRequest { Amount = 10000, PaymentMethod = "Vnpay" }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.SetWalletPin(new SetWalletPinRequest { Pin = "123456", ConfirmPin = "123456" }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.ChangeWalletPin(new ChangeWalletPinRequest { OldPin = "123456", NewPin = "654321", ConfirmNewPin = "654321" }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.ForgotWalletPin(new ForgotWalletPinRequest { Channel = "Email" }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.ResetWalletPin(new ResetWalletPinRequest { Otp = "123456", NewPin = "654321", ConfirmNewPin = "654321" }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.WithdrawWallet(new WithdrawWalletRequest { Amount = 50000, BankName = "VCB", BankAccountNumber = "123", BankAccountHolder = "HOLDER", Pin = "123456" }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.TransferWallet(new TransferWalletRequest { Amount = 50000, Pin = "123456", ReceiverUserId = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.GetWalletQr(ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.LookupRecipientByPhone("0912345678", ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.ResolveRecipientQr(new ResolveQrRequest { QrData = "SPACEIN:123" }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.PayBookingWithWallet(new PayBookingWithWalletRequest { BookingId = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.UpdateWalletSettings(new UpdateWalletSettingsRequest(), ct));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.ToggleWalletLock(new ToggleWalletLockRequest { Lock = true, Reason = "Reason" }, ct));
    }

    [Fact]
    public async Task WalletController_AuthenticatedCalls_ShouldExecuteSuccessfully()
    {
        var mockSender = new Mock<ISender>();
        var logger = NullLogger<WalletController>.Instance;
        var controller = new WalletController(mockSender.Object);
        var userId = Guid.NewGuid();

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Forwarded-For"] = "192.168.1.100, 10.0.0.1";
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, "user@test.com"),
            new Claim("fullName", "Nguyen Van A"),
            new Claim(ClaimTypes.Role, "Admin")
        ], "TestAuth"));

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        var ct = CancellationToken.None;

        // Topup
        mockSender.Setup(s => s.Send(It.IsAny<TopupWalletCommand>(), ct))
            .ReturnsAsync(new TopupWalletResponseDto(Guid.NewGuid(), "Direct", 10000m, 50000m, "https://pay.vn", "Success"));
        var topupResult = await controller.TopupWallet(new TopupWalletRequest { Amount = 10000, PaymentMethod = "Direct", Description = "Desc", ReturnUrl = "https://return", CancelUrl = "https://cancel" }, ct);
        Assert.IsType<ObjectResult>(topupResult);

        // ForgotWalletPin
        mockSender.Setup(s => s.Send(It.IsAny<ForgotWalletPinCommand>(), ct))
            .ReturnsAsync(new ForgotWalletPinResponseDto("Email", "u***@test.com", 600, null));
        var forgotResult = await controller.ForgotWalletPin(new ForgotWalletPinRequest { Channel = "Email" }, ct);
        Assert.IsType<ObjectResult>(forgotResult);

        // ResetWalletPin
        mockSender.Setup(s => s.Send(It.IsAny<ResetWalletPinCommand>(), ct))
            .ReturnsAsync(true);
        var resetResult = await controller.ResetWalletPin(new ResetWalletPinRequest { Otp = "123456", NewPin = "654321", ConfirmNewPin = "654321" }, ct);
        Assert.IsType<OkObjectResult>(resetResult);

        // Withdraw
        mockSender.Setup(s => s.Send(It.IsAny<WithdrawWalletCommand>(), ct))
            .ReturnsAsync(new WithdrawWalletResponseDto(Guid.NewGuid(), 50000, 10000, "VCB", "123", "HOLDER", "Completed", DateTime.UtcNow));
        var withdrawResult = await controller.WithdrawWallet(new WithdrawWalletRequest { Amount = 50000, BankName = "VCB", BankAccountNumber = "123", BankAccountHolder = "HOLDER", Pin = "123456", Note = "note" }, ct);
        Assert.IsType<ObjectResult>(withdrawResult);

        // Transfer
        mockSender.Setup(s => s.Send(It.IsAny<TransferWalletCommand>(), ct))
            .ReturnsAsync(new TransferWalletResponseDto(Guid.NewGuid(), Guid.NewGuid(), 50000, 10000, "Completed", DateTime.UtcNow));
        var transferResult = await controller.TransferWallet(new TransferWalletRequest { Amount = 50000, Pin = "123456", ReceiverPhone = "0987654321", Note = "note" }, ct);
        Assert.IsType<ObjectResult>(transferResult);

        // GetWalletQr
        mockSender.Setup(s => s.Send(It.IsAny<GetWalletQrQuery>(), ct))
            .ReturnsAsync(new WalletQrDto(Guid.NewGuid(), userId, "Nguyen A", "CARD123", "SPACEIN:123", "https://qr.png"));
        var qrResult = await controller.GetWalletQr(ct);
        Assert.IsType<OkObjectResult>(qrResult);

        // LookupRecipientByPhone
        mockSender.Setup(s => s.Send(It.IsAny<LookupWalletRecipientQuery>(), ct))
            .ReturnsAsync(new WalletRecipientDto(Guid.NewGuid(), "Nguyen ***", "091***678", true));
        var recipientResult = await controller.LookupRecipientByPhone("0912345678", ct);
        Assert.IsType<OkObjectResult>(recipientResult);

        // ResolveRecipientQr
        var resolveResult = await controller.ResolveRecipientQr(new ResolveQrRequest { QrData = "SPACEIN:123" }, ct);
        Assert.IsType<OkObjectResult>(resolveResult);

        // ToggleWalletLock
        mockSender.Setup(s => s.Send(It.IsAny<ToggleWalletLockCommand>(), ct))
            .ReturnsAsync(new WalletDto(Guid.NewGuid(), 50000m, "VND", "Locked", false, 50000m, 1000000m, 5000000m, 0m, false, DateTime.UtcNow));
        var lockResult = await controller.ToggleWalletLock(new ToggleWalletLockRequest { Lock = true, Reason = "test lock" }, ct);
        Assert.IsType<OkObjectResult>(lockResult);
    }

    [Fact]
    public async Task PaymentsController_BranchTests()
    {
        var mockSender = new Mock<ISender>();
        var logger = NullLogger<PaymentsController>.Instance;
        var controller = new PaymentsController(mockSender.Object, logger);
        var userId = Guid.NewGuid();

        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, "Admin")
        ], "TestAuth"));
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        var ct = CancellationToken.None;

        // ProcessVnpayReturn: null result throws BadRequestException
        mockSender.Setup(s => s.Send(It.IsAny<ProcessVnpayReturnCommand>(), ct))
            .ReturnsAsync((PaymentTransactionDto?)null);
        await Assert.ThrowsAsync<BadRequestException>(() => controller.ProcessVnpayReturn(ct));

        // ProcessVnpayReturn: failed transaction message
        var txnFailed = PaymentTransaction.Create("TXN_FAIL", 50000m, "Order", PaymentMethod.Vnpay, PaymentType.SessionFee, "ORD1", userId);
        txnFailed.MarkAsFailed("Sai checksum", "97");
        var failedDto = PaymentTransactionDto.FromEntity(txnFailed);

        mockSender.Setup(s => s.Send(It.IsAny<ProcessVnpayReturnCommand>(), ct))
            .ReturnsAsync(failedDto);
        var returnResult = await controller.ProcessVnpayReturn(ct);
        Assert.IsType<OkObjectResult>(returnResult);

        // GetDebtPaymentBySession: null throws NotFoundException
        mockSender.Setup(s => s.Send(It.IsAny<GetDebtPaymentBySessionQuery>(), ct))
            .ReturnsAsync((PaymentTransactionDto?)null);
        await Assert.ThrowsAsync<NotFoundException>(() => controller.GetDebtPaymentBySession("sess-1", ct));

        // GetPayosPaymentStatus: null throws NotFoundException
        mockSender.Setup(s => s.Send(It.IsAny<GetPayosPaymentByOrderCodeQuery>(), ct))
            .ReturnsAsync((PaymentTransactionDto?)null);
        await Assert.ThrowsAsync<NotFoundException>(() => controller.GetPayosPaymentStatus(123456L, ct));

        // GetPaymentById: null throws NotFoundException
        mockSender.Setup(s => s.Send(It.IsAny<GetPaymentByIdQuery>(), ct))
            .ReturnsAsync((PaymentTransactionDto?)null);
        await Assert.ThrowsAsync<NotFoundException>(() => controller.GetPaymentById(Guid.NewGuid(), ct));

        // GetPaymentByReference: null throws NotFoundException
        mockSender.Setup(s => s.Send(It.IsAny<GetPaymentByReferenceQuery>(), ct))
            .ReturnsAsync((PaymentTransactionDto?)null);
        await Assert.ThrowsAsync<NotFoundException>(() => controller.GetPaymentByReference("REF123", ct));

        // GetPaymentHistory: unauthenticated throws
        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.GetPaymentHistory(null, 1, 20, ct, null));

        // GetPaymentHistory: with pageNumber override
        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, userId.ToString())
        ], "TestAuth"));

        mockSender.Setup(s => s.Send(It.IsAny<GetPaymentHistoryQuery>(), ct))
            .ReturnsAsync(new PagedPaymentHistoryDto([], 0, 2, 10, 0));
        var historyResult = await controller.GetPaymentHistory(null, 1, 10, ct, 2);
        Assert.IsType<OkObjectResult>(historyResult);

        // GetPaymentHistory with pageNumber <= 0 falls back to page
        var histFallback = await controller.GetPaymentHistory(null, 2, 10, ct, -1);
        Assert.IsType<OkObjectResult>(histFallback);

        // CreateVnpayPaymentUrl with X-Forwarded-For
        controller.ControllerContext.HttpContext.Request.Headers["X-Forwarded-For"] = "203.0.113.195, 70.41.3.18";
        mockSender.Setup(s => s.Send(It.IsAny<CreateVnpayPaymentUrlCommand>(), ct))
            .ReturnsAsync(new CreatePaymentUrlResponseDto(Guid.NewGuid(), "TXN1", "https://vnpay.vn", 10000m, "info"));
        var vnpUrlRes = await controller.CreateVnpayPaymentUrl(new CreateVnpayPaymentRequest { Amount = 10000, OrderInfo = "info" }, ct);
        Assert.IsType<OkObjectResult>(vnpUrlRes);

        // CreateDebtPaymentUrl
        mockSender.Setup(s => s.Send(It.IsAny<CreateDebtPaymentUrlCommand>(), ct))
            .ReturnsAsync(new CreateDebtPaymentUrlResponseDto(Guid.NewGuid(), "TXN2", "https://debt.vn", "QR", 123456L, 50000m, "sess-1", PaymentMethod.Vnpay));
        var debtRes = await controller.CreateDebtPaymentUrl(new CreateDebtPaymentRequest { SessionId = "sess-1", LicensePlate = "51A-12345", Amount = 50000, PaymentMethod = PaymentMethod.Vnpay }, ct);
        Assert.IsType<OkObjectResult>(debtRes);

        // ProcessVnpayReturn with Completed status
        var txnCompleted = PaymentTransaction.Create("TXN_COMP", 50000m, "Order", PaymentMethod.Vnpay, PaymentType.SessionFee, "ORD1", userId);
        typeof(PaymentTransaction).GetProperty("Status")!.SetValue(txnCompleted, PaymentStatus.Completed);
        mockSender.Setup(s => s.Send(It.IsAny<ProcessVnpayReturnCommand>(), ct))
            .ReturnsAsync(PaymentTransactionDto.FromEntity(txnCompleted));
        var returnCompletedRes = await controller.ProcessVnpayReturn(ct);
        Assert.IsType<OkObjectResult>(returnCompletedRes);
    }

    [Fact]
    public void InternalPortInterceptor_ShouldCoverAllBranches()
    {
        // 1. Without config -> DefaultGrpcPort (5107)
        var emptyConfig = new ConfigurationBuilder().Build();
        var interceptorDefault = new InternalPortInterceptor(emptyConfig);
        Assert.NotNull(interceptorDefault);

        // 2. With config url
        var configWithUrl = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Kestrel:Endpoints:gRpc:Url"] = "http://localhost:5005"
            })
            .Build();
        var interceptorCustom = new InternalPortInterceptor(configWithUrl);
        Assert.NotNull(interceptorCustom);
    }

    [Fact]
    public async Task RecipientLookupRateLimit_ShouldCoverBranches()
    {
        var services = new ServiceCollection();
        var inMemory = new Dictionary<string, string?>
        {
            ["Payment:RecipientLookupPermitPerMinute"] = "-1"
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(inMemory).Build();
        services.AddRecipientLookupRateLimit(config);

        var sp = services.BuildServiceProvider();
        var limiterOptions = sp.GetRequiredService<IOptions<RateLimiterOptions>>().Value;
        Assert.Equal(StatusCodes.Status429TooManyRequests, limiterOptions.RejectionStatusCode);

        // Test OnRejected delegate
        var httpContext = new DefaultHttpContext();
        httpContext.Response.Body = new MemoryStream();
        var mockLease = new Mock<RateLimitLease>();
        var onRejectedContext = new OnRejectedContext
        {
            HttpContext = httpContext,
            Lease = mockLease.Object
        };

        if (limiterOptions.OnRejected != null)
        {
            await limiterOptions.OnRejected(onRejectedContext, CancellationToken.None);
            Assert.Equal(StatusCodes.Status429TooManyRequests, httpContext.Response.StatusCode);
        }

        // Test private PartitionKey branches via reflection
        var partitionKeyMethod = typeof(RecipientLookupRateLimit).GetMethod("PartitionKey",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(partitionKeyMethod);

        // 1. With NameIdentifier
        var ctx1 = new DefaultHttpContext();
        ctx1.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-123")]));
        var key1 = partitionKeyMethod.Invoke(null, [ctx1]);
        Assert.Equal("user:user-123", key1);

        // 2. With sub
        var ctx2 = new DefaultHttpContext();
        ctx2.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "user-sub-456")]));
        var key2 = partitionKeyMethod.Invoke(null, [ctx2]);
        Assert.Equal("user:user-sub-456", key2);

        // 3. No user, remote IP set
        var ctx3 = new DefaultHttpContext();
        ctx3.Connection.RemoteIpAddress = IPAddress.Loopback;
        var key3 = partitionKeyMethod.Invoke(null, [ctx3]);
        Assert.Equal("ip:127.0.0.1", key3);

        // 4. No user, remote IP null
        var ctx4 = new DefaultHttpContext();
        var key4 = partitionKeyMethod.Invoke(null, [ctx4]);
        Assert.Equal("ip:unknown", key4);
    }

    [Fact]
    public void LookupWalletRecipientHandler_HelperMethods_ShouldCoverAllBranches()
    {
        // MaskFullName tests
        Assert.Equal(string.Empty, LookupWalletRecipientHandler.MaskFullName("   "));
        Assert.Equal("A", LookupWalletRecipientHandler.MaskFullName("A"));
        Assert.Equal("A***", LookupWalletRecipientHandler.MaskFullName("An"));
        Assert.Equal("Nguyen A", LookupWalletRecipientHandler.MaskFullName("Nguyen An"));
        Assert.Equal("Nguyen V*** A", LookupWalletRecipientHandler.MaskFullName("Nguyen Van An"));

        // MaskPhoneNumber tests via reflection
        var maskPhoneMethod = typeof(LookupWalletRecipientHandler).GetMethod("MaskPhoneNumber",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        Assert.NotNull(maskPhoneMethod);
        Assert.Equal(string.Empty, maskPhoneMethod.Invoke(null, [null]));
        Assert.Equal(string.Empty, maskPhoneMethod.Invoke(null, ["   "]));
        Assert.Equal("*****", maskPhoneMethod.Invoke(null, ["12345"]));
        Assert.Equal("091****678", maskPhoneMethod.Invoke(null, ["0912345678"]));
    }

    [Fact]
    public async Task LookupWalletRecipientHandler_EdgeCases_ShouldCoverAllBranches()
    {
        var walletRepo = new Mock<IWalletRepository>();
        var qrService = new Mock<IWalletQrService>();
        var userContactGateway = new Mock<IUserContactGateway>();
        var logger = NullLogger<LookupWalletRecipientHandler>.Instance;

        var handler = new LookupWalletRecipientHandler(walletRepo.Object, qrService.Object, userContactGateway.Object, logger);
        var currentUserId = Guid.NewGuid();

        // 1. QrData is invalid
        qrService.Setup(q => q.DecodeStaticQr("invalid"))
            .Returns(new DecodedWalletQrResult(false, null, null, "Invalid"));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            handler.Handle(new LookupWalletRecipientQuery(currentUserId, QrData: "invalid"), CancellationToken.None));

        // 2. QrData with WalletId not found
        var targetWalletId = Guid.NewGuid();
        qrService.Setup(q => q.DecodeStaticQr("wallet-qr"))
            .Returns(new DecodedWalletQrResult(true, null, targetWalletId, null));
        walletRepo.Setup(w => w.GetByIdAsync(targetWalletId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Wallet?)null);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new LookupWalletRecipientQuery(currentUserId, QrData: "wallet-qr"), CancellationToken.None));

        // 3. QrData with valid WalletId
        var targetUserId = Guid.NewGuid();
        var targetWallet = Wallet.Create(targetUserId);
        walletRepo.Setup(w => w.GetByIdAsync(targetWalletId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetWallet);
        walletRepo.Setup(w => w.GetByUserIdAsync(targetUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetWallet);

        var result = await handler.Handle(new LookupWalletRecipientQuery(currentUserId, QrData: "wallet-qr"), CancellationToken.None);
        Assert.Equal(targetUserId, result.UserId);

        // 4. QrData decoded with neither UserId nor WalletId
        qrService.Setup(q => q.DecodeStaticQr("empty-qr"))
            .Returns(new DecodedWalletQrResult(true, null, null, null));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            handler.Handle(new LookupWalletRecipientQuery(currentUserId, QrData: "empty-qr"), CancellationToken.None));

        // 5. Transfer to self throws BadRequestException
        qrService.Setup(q => q.DecodeStaticQr("self-qr"))
            .Returns(new DecodedWalletQrResult(true, currentUserId, null, null));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            handler.Handle(new LookupWalletRecipientQuery(currentUserId, QrData: "self-qr"), CancellationToken.None));

        // 6. Direct ReceiverUserId lookup
        var anotherUserId = Guid.NewGuid();
        var anotherWallet = Wallet.Create(anotherUserId);
        walletRepo.Setup(w => w.GetByUserIdAsync(anotherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(anotherWallet);
        userContactGateway.Setup(u => u.GetUserContactAsync(anotherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(anotherUserId, "Tran Thi B", "0987654321", "b@test.com"));

        var resultDirect = await handler.Handle(new LookupWalletRecipientQuery(currentUserId, ReceiverUserId: anotherUserId), CancellationToken.None);
        Assert.Equal(anotherUserId, resultDirect.UserId);

        // 7. Neither phone, qr, nor id
        await Assert.ThrowsAsync<BadRequestException>(() =>
            handler.Handle(new LookupWalletRecipientQuery(currentUserId), CancellationToken.None));
    }

    [Fact]
    public void Wallet_DomainMethods_ShouldCoverAllBranches()
    {
        var userId = Guid.NewGuid();

        // Create exceptions
        Assert.Throws<ArgumentException>(() => Wallet.Create(Guid.Empty));
        Assert.Throws<ArgumentException>(() => Wallet.Create(userId, -100m));

        var wallet = Wallet.Create(userId, 50000m, " vnd ");
        Assert.Equal("VND", wallet.Currency);
        Assert.False(wallet.HasPin);
        Assert.False(wallet.IsLowBalance);

        // IsLowBalance
        wallet.UpdateSettings(100000m, 500000m, 2000000m);
        Assert.True(wallet.IsLowBalance);

        // Negative update settings guards
        Assert.Throws<ArgumentException>(() => wallet.UpdateSettings(-1, 100, 100));
        Assert.Throws<ArgumentException>(() => wallet.UpdateSettings(100, -1, 100));
        Assert.Throws<ArgumentException>(() => wallet.UpdateSettings(100, 100, -1));

        // SetPin guards
        Assert.Throws<ArgumentException>(() => wallet.SetPin("   "));
        wallet.SetPin("hash123");
        Assert.True(wallet.HasPin);
        Assert.Throws<InvalidOperationException>(() => wallet.SetPin("hash456")); // already has pin

        // ChangePin guards
        Assert.Throws<ArgumentException>(() => wallet.ChangePin("   "));
        wallet.ChangePin("newhash");

        // RecordFailedPinAttempt
        wallet.RecordFailedPinAttempt(3);
        wallet.RecordFailedPinAttempt(3);
        wallet.ResetFailedPinAttempts();
        Assert.Equal(0, wallet.FailedPinAttempts);

        wallet.RecordFailedPinAttempt(2);
        wallet.RecordFailedPinAttempt(2);
        Assert.Equal(WalletStatus.Locked, wallet.Status);

        // Locked operations throw InvalidOperationException
        Assert.Throws<InvalidOperationException>(() => wallet.Deposit(1000));
        Assert.Throws<InvalidOperationException>(() => wallet.Withdraw(1000));
        Assert.Throws<InvalidOperationException>(() => wallet.Deduct(1000));
        Assert.Throws<InvalidOperationException>(() => wallet.SetPin("pin"));
        Assert.Throws<InvalidOperationException>(() => wallet.ChangePin("pin"));

        // Unlock
        wallet.Unlock();
        Assert.Equal(WalletStatus.Active, wallet.Status);

        // Amount <= 0 guards
        Assert.Throws<ArgumentException>(() => wallet.Deposit(0));
        Assert.Throws<ArgumentException>(() => wallet.Withdraw(0));
        Assert.Throws<ArgumentException>(() => wallet.Deduct(0));
        Assert.Throws<ArgumentException>(() => wallet.Refund(0));

        // Insufficient balance guards
        Assert.Throws<InvalidOperationException>(() => wallet.Withdraw(1000000m));
        Assert.Throws<InvalidOperationException>(() => wallet.Deduct(1000000m));

        // Successful operations
        wallet.Deposit(50000m);
        wallet.Withdraw(20000m);
        wallet.Deduct(10000m);
        wallet.Refund(5000m);
        Assert.Equal(75000m, wallet.Balance);
    }

    [Fact]
    public void PaymentReceipt_PaymentTransaction_VatInvoice_InvoiceAuditLog_Branches()
    {
        var paymentId = Guid.NewGuid();

        // PaymentReceipt guards
        Assert.Throws<ArgumentException>(() => PaymentReceipt.Create("", paymentId, null, null, null, null, 1000, PaymentMethod.Vnpay, PaymentType.SessionFee));
        Assert.Throws<ArgumentException>(() => PaymentReceipt.Create("REC1", Guid.Empty, null, null, null, null, 1000, PaymentMethod.Vnpay, PaymentType.SessionFee));
        Assert.Throws<ArgumentException>(() => PaymentReceipt.Create("REC1", paymentId, null, null, null, null, 0, PaymentMethod.Vnpay, PaymentType.SessionFee));

        var receipt = PaymentReceipt.Create("REC1", paymentId, "ORD1", null, "Buyer", "51A-12345", 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee, "Lot A", "Note");
        receipt.Cancel("Mistake");
        Assert.Equal(ReceiptStatus.Cancelled, receipt.Status);
        Assert.Contains("Cancel reason: Mistake", receipt.Notes);

        var receipt2 = PaymentReceipt.Create("REC2", paymentId, null, null, null, null, 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee);
        receipt2.Cancel("Mistake 2");
        Assert.Equal("Mistake 2", receipt2.Notes);

        // PaymentTransaction guards & methods
        Assert.Throws<ArgumentException>(() => PaymentTransaction.Create("", 1000, "info"));
        Assert.Throws<ArgumentException>(() => PaymentTransaction.Create("TXN1", 0, "info"));

        var txn = PaymentTransaction.Create("TXN1", 50000m, "  ");
        Assert.Equal("Payment for Smart Parking", txn.OrderInfo);
        Assert.Equal(PaymentStatus.Pending, txn.Status);

        txn.MarkAsCompleted("VNP123", "NCB", "BT123", "ATM", null, null);
        Assert.Equal(PaymentStatus.Success, txn.Status);
        Assert.Equal("00", txn.VnpayResponseCode);

        txn.MarkAsFailed("Failed", "99");
        Assert.Equal(PaymentStatus.Failed, txn.Status);

        txn.MarkAsCancelled("User cancelled");
        Assert.Equal(PaymentStatus.Canceled, txn.Status);

        txn.MarkAsCanceledDueToNetwork(3, "Timeout");
        Assert.Equal(3, txn.RetryCount);

        txn.MarkAsExpired();
        Assert.Equal(PaymentStatus.Expired, txn.Status);

        // VatInvoice guards & methods
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("", "C26", paymentId, null, null, "S", "1", "A", "P", "B", "2", "BA", "BE", "BN", 100, 0.1m, "W"));
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV1", "", paymentId, null, null, "S", "1", "A", "P", "B", "2", "BA", "BE", "BN", 100, 0.1m, "W"));
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV1", "C26", Guid.Empty, null, null, "S", "1", "A", "P", "B", "2", "BA", "BE", "BN", 100, 0.1m, "W"));
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV1", "C26", paymentId, null, null, "S", "1", "A", "P", "B", "2", "BA", "BE", "BN", 0, 0.1m, "W"));
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV1", "C26", paymentId, null, null, "S", "1", "A", "P", "", "2", "BA", "BE", "BN", 100, 0.1m, "W"));
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV1", "C26", paymentId, null, null, "S", "1", "A", "P", "B", "", "BA", "BE", "BN", 100, 0.1m, "W"));
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV1", "C26", paymentId, null, null, "S", "1", "A", "P", "B", "2", "", "BE", "BN", 100, 0.1m, "W"));
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV1", "C26", paymentId, null, null, "S", "1", "A", "P", "B", "2", "BA", "", "BN", 100, 0.1m, "W"));

        var invoice = VatInvoice.Create("INV1", "C26", paymentId, null, null, "Seller", "123", "Addr", "090", "Buyer", "456", "BAddr", "b@test.com", "BName", 110000m, 0.1m, "Words");
        Assert.Equal(VatInvoiceStatus.Issued, invoice.Status);
        invoice.Cancel();
        Assert.Equal(VatInvoiceStatus.Cancelled, invoice.Status);

        // Individual VatInvoice & WalletTopup receipt guards + VatCalculator + PiiMasker
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV2", "1C26TML", paymentId, null, null, "Seller", "123", "Addr", "090", null, null, null, "b@test.com", "Khach", 50000m, 0.1m, "Words", InvoiceType.Individual, buyerPhone: ""));
        Assert.Throws<ArgumentException>(() => VatInvoice.Create("INV2", "1C26TML", paymentId, null, null, "Seller", "123", "Addr", "090", null, null, null, "b@test.com", "Khach", 50000m, 0.1m, "Words", InvoiceType.Individual, buyerPhone: "0901234567", buyerCitizenId: "123"));
        var indInv = VatInvoice.Create("INV2", "1C26TML", paymentId, null, null, "Seller", "123", "Addr", "090", "Ignored", "0312", "Addr", "b@test.com", "Khach", 50000m, 0.1m, "Words", InvoiceType.Individual, buyerPhone: "0901234567", buyerCitizenId: "079099001234");
        Assert.Null(indInv.BuyerCompanyName);
        Assert.Null(indInv.BuyerTaxCode);
        Assert.Null(indInv.BuyerAddress);
        Assert.Equal(45455m, indInv.PreTaxAmount);
        Assert.Equal(4545m, indInv.VatAmount);

        var topupReceipt = PaymentReceipt.Create("REC_TOPUP", paymentId, "REF_T", Guid.NewGuid(), null, null, 100000m, PaymentMethod.PayOs, PaymentType.WalletTopup);
        Assert.Equal(0m, topupReceipt.VatRate);
        Assert.Equal(0m, topupReceipt.VatAmount);
        Assert.Equal(100000m, topupReceipt.PreTaxAmount);

        Assert.Equal("********1234", PiiMasker.MaskCitizenId("079099001234"));
        Assert.Null(PiiMasker.MaskCitizenId(null));
        Assert.Throws<ArgumentException>(() => VatCalculator.CalculateInclusive(0m, 0.1m));
        Assert.Throws<ArgumentException>(() => VatCalculator.CalculateInclusive(1000m, 1.5m));

        // WalletTransaction factories
        var wId = Guid.NewGuid();
        var uId = Guid.NewGuid();
        var topup = WalletTransaction.CreateTopup(wId, uId, 10000, 0, "", null);
        Assert.Equal("Nạp tiền vào ví", topup.Description);

        var withdraw = WalletTransaction.CreateWithdraw(wId, uId, 10000, 20000, "VCB", "123", "NAME", "", null);
        Assert.Contains("VCB", withdraw.Description);

        var pay = WalletTransaction.CreatePayment(wId, uId, 10000, 20000, "", null);
        Assert.Equal("Thanh toán dịch vụ gửi xe", pay.Description);

        var refund = WalletTransaction.CreateRefund(wId, uId, 10000, 20000, "", null);
        Assert.Equal("Hoàn tiền dịch vụ", refund.Description);

        var transferOut = WalletTransaction.CreateTransferOut(wId, uId, 10000, 20000, Guid.NewGuid(), "", null);
        Assert.Contains("Chuyển tiền", transferOut.Description);

        var transferIn = WalletTransaction.CreateTransferIn(wId, uId, 10000, 20000, Guid.NewGuid(), "", null);
        Assert.Contains("Nhận tiền", transferIn.Description);

        // InvoiceAuditLog
        var audit = InvoiceAuditLog.Record(InvoiceAuditAction.CreateReceipt, null, paymentId, uId, "actor@test.com", "127.0.0.1", "Chrome", "Details");
        Assert.Equal(InvoiceAuditAction.CreateReceipt, audit.Action);
    }

    [Fact]
    public void VietnameseNumberToWordsConverter_AllBranches()
    {
        var converter = new VietnameseNumberToWordsConverter();

        Assert.Equal("Không đồng chẵn.", converter.ConvertToVietnameseWords(0));
        Assert.Equal("1,000,000,000,000,000 đồng.", converter.ConvertToVietnameseWords(1_000_000_000_000_000m));

        // Negative numbers
        var neg = converter.ConvertToVietnameseWords(-50000);
        Assert.StartsWith("Âm", neg);

        // Tens > 1 unit variations: 21 (mốt), 24 (tư), 25 (lăm), 26 (sáu), 20 (chẵn)
        Assert.Contains("mốt", converter.ConvertToVietnameseWords(21));
        Assert.Contains("tư", converter.ConvertToVietnameseWords(24));
        Assert.Contains("lăm", converter.ConvertToVietnameseWords(25));
        Assert.Contains("sáu", converter.ConvertToVietnameseWords(26));
        Assert.Contains("mươi", converter.ConvertToVietnameseWords(20));

        // Tens == 1 variations: 15 (lăm), 12 (hai), 10
        Assert.Contains("lăm", converter.ConvertToVietnameseWords(15));
        Assert.Contains("hai", converter.ConvertToVietnameseWords(12));
        Assert.Contains("mười", converter.ConvertToVietnameseWords(10), StringComparison.OrdinalIgnoreCase);

        // Tens == 0 variations: 105 (linh năm), 5 (năm), 100 (trăm)
        Assert.Contains("linh năm", converter.ConvertToVietnameseWords(105));
        Assert.Contains("Năm đồng chẵn.", converter.ConvertToVietnameseWords(5));
        Assert.Contains("Một trăm đồng chẵn.", converter.ConvertToVietnameseWords(100));
    }

    [Fact]
    public void WalletQrService_AllBranches()
    {
        var config = new ConfigurationBuilder().Build();
        var logger = NullLogger<WalletQrService>.Instance;
        var qrService = new WalletQrService(config, logger);

        // Null / whitespace
        Assert.False(qrService.DecodeStaticQr("").IsValid);

        // Generated QR roundtrip
        var uId = Guid.NewGuid();
        var wId = Guid.NewGuid();
        var payload = qrService.GenerateStaticQrPayload(uId, wId);
        var decoded = qrService.DecodeStaticQr(payload);
        Assert.True(decoded.IsValid);
        Assert.Equal(uId, decoded.UserId);
        Assert.Equal(wId, decoded.WalletId);

        // Tampered signature
        var tampered = payload[..^4] + "ffff";
        Assert.False(qrService.DecodeStaticQr(tampered).IsValid);

        // Invalid GUIDs in standard format
        Assert.False(qrService.DecodeStaticQr("SPACEIN:WALLET:invalid:invalid:sig").IsValid);

        // 3 parts: SPACEIN:WALLET:{userId}
        var shortFormat = $"SPACEIN:WALLET:{uId}";
        var decodedShort = qrService.DecodeStaticQr(shortFormat);
        Assert.True(decodedShort.IsValid);
        Assert.Equal(uId, decodedShort.UserId);

        // Legacy format: SPACEIN-WALLET:{walletId}:card
        var legacyFormat = $"SPACEIN-WALLET:{wId}:CARD123";
        var decodedLegacy = qrService.DecodeStaticQr(legacyFormat);
        Assert.True(decodedLegacy.IsValid);
        Assert.Equal(wId, decodedLegacy.WalletId);

        // Raw GUID
        var decodedRaw = qrService.DecodeStaticQr(uId.ToString());
        Assert.True(decodedRaw.IsValid);
        Assert.Equal(uId, decodedRaw.UserId);

        // Unsupported format
        Assert.False(qrService.DecodeStaticQr("UNKNOWN:FORMAT").IsValid);
        // 4 parts: SPACEIN:WALLET:a:b (neither >= 5 nor == 3)
        Assert.False(qrService.DecodeStaticQr("SPACEIN:WALLET:a:b").IsValid);
        // legacy 1 part: SPACEIN-WALLET:
        Assert.False(qrService.DecodeStaticQr("SPACEIN-WALLET:").IsValid);
        // legacy invalid guid: SPACEIN-WALLET:invalid-guid:card
        Assert.False(qrService.DecodeStaticQr("SPACEIN-WALLET:invalid-guid:card").IsValid);

        // BuildQrImageUrl
        var imgUrl = qrService.BuildQrImageUrl("test-data", 300);
        Assert.Contains("size=300x300", imgUrl);
    }

    [Fact]
    public void VnpayService_AllBranches()
    {
        var settings = new VnpaySettings
        {
            TmnCode = "TMN123",
            HashSecret = "SECRET123",
            BaseUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html",
            ReturnUrl = "https://default.return"
        };
        var options = Options.Create(settings);
        var logger = NullLogger<VnpayService>.Instance;
        var service = new VnpayService(options, logger);

        // CreatePaymentUrl with Utc date, custom return url
        var req = new VnpayPaymentRequest(
            "TXN123", 50000m, "Payment order", "127.0.0.1", DateTime.UtcNow, "https://custom.return");
        var url = service.CreatePaymentUrl(req);
        Assert.Contains("vnp_SecureHash=", url);
        Assert.Contains("custom.return", url);

        // ValidateCallback empty params
        var emptyRes = service.ValidateCallback(new Dictionary<string, string>());
        Assert.False(emptyRes.IsSuccess);

        // Valid signature & success response
        var validParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Amount"] = "10000000",
            ["vnp_BankCode"] = "NCB",
            ["vnp_BankTranNo"] = "BT123456",
            ["vnp_CardType"] = "ATM",
            ["vnp_PayDate"] = "20261112100000",
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionNo"] = "12345678",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TxnRef"] = "TXN_OK"
        };
        var hashData = string.Join("&", validParams.Select(kv => $"{WebUtility.UrlEncode(kv.Key)}={WebUtility.UrlEncode(kv.Value)}"));
        using (var hmac = new System.Security.Cryptography.HMACSHA512(System.Text.Encoding.UTF8.GetBytes("SECRET123")))
        {
            var hashHex = Convert.ToHexStringLower(hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(hashData)));
            validParams["vnp_SecureHash"] = hashHex;
            validParams["vnp_SecureHashType"] = "SHA512";
        }
        var successRes = service.ValidateCallback(validParams);
        Assert.True(successRes.IsSuccess);
        Assert.True(successRes.IsValidSignature);
        Assert.Equal(100000m, successRes.Amount);
        Assert.NotNull(successRes.PayDate);

        // Fail closed without secret
        var noSecretService = new VnpayService(Options.Create(new VnpaySettings { HashSecret = "" }), logger);
        var noSecretRes = noSecretService.ValidateCallback(validParams);
        Assert.False(noSecretRes.IsSuccess);

        // ValidateCallback with all response codes
        string[] codes = ["00", "07", "09", "10", "11", "12", "13", "24", "51", "65", "75", "79", "97", "99"];
        foreach (var code in codes)
        {
            var dict = new Dictionary<string, string>
            {
                ["vnp_TxnRef"] = "TXN123",
                ["vnp_Amount"] = "5000000",
                ["vnp_ResponseCode"] = code,
                ["vnp_TransactionStatus"] = code,
                ["vnp_PayDate"] = "20261112100000",
                ["vnp_SecureHash"] = "invalid_hash"
            };
            var res = service.ValidateCallback(dict);
            Assert.False(res.IsSuccess);
            Assert.NotNull(res.ErrorMessage);
        }
    }

    [Fact]
    public void HtmlRenderers_AllBranches()
    {
        var wordsConverter = new VietnameseNumberToWordsConverter();
        var receiptRenderer = new ReceiptHtmlRenderer(wordsConverter);
        var vatRenderer = new VatInvoiceHtmlRenderer();

        var paymentId = Guid.NewGuid();
        var txn = PaymentTransaction.Create("TXN1", 50000m, "Parking fee");

        // ReceiptHtmlRenderer: Issued vs Cancelled, with/without lot & plate
        var receiptIssued = PaymentReceipt.Create("REC1", paymentId, "ORD1", null, "John", "51A-99999", 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee, "Lot A");
        var htmlIssued = receiptRenderer.RenderReceiptHtml(receiptIssued, txn);
        Assert.Contains("ĐÃ THANH TOÁN THÀNH CÔNG", htmlIssued);
        Assert.Contains("Lot A", htmlIssued);
        Assert.Contains("51A-99999", htmlIssued);

        var receiptCancelled = PaymentReceipt.Create("REC2", paymentId, null, null, null, null, 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee);
        receiptCancelled.Cancel("Voided");
        var htmlCancelled = receiptRenderer.RenderReceiptHtml(receiptCancelled, txn);
        Assert.Contains("BIÊN NHẬN ĐÃ BỊ HỦY", htmlCancelled);

        // VatInvoiceHtmlRenderer: Issued vs Cancelled
        var invoiceIssued = VatInvoice.Create("INV1", "C26", paymentId, null, null, "S", "1", "A", "P", "B", "2", "BA", "BE", "BN", 110000m, 0.1m, "Words");
        var htmlInvoiceIssued = vatRenderer.RenderVatInvoiceHtml(invoiceIssued, txn);
        Assert.Contains("HÓA ĐƠN GỐC (HỢP LỆ)", htmlInvoiceIssued);

        invoiceIssued.Cancel();
        var htmlInvoiceCancelled = vatRenderer.RenderVatInvoiceHtml(invoiceIssued, txn);
        Assert.Contains("HÓA ĐƠN ĐÃ BỊ HỦY", htmlInvoiceCancelled);

        // VatInvoiceStatus.Draft
        var draftInvoice = VatInvoice.Create("INV_DRAFT", "C26", paymentId, null, null, "S", "1", "A", "P", "B", "2", "BA", "BE", "BN", 110000m, 0.1m, "Words");
        typeof(VatInvoice).GetProperty("Status")!.SetValue(draftInvoice, VatInvoiceStatus.Draft);
        var htmlDraft = vatRenderer.RenderVatInvoiceHtml(draftInvoice, txn);
        Assert.Contains("DỰ THẢO (DRAFT)", htmlDraft);
    }

    [Fact]
    public void ReturnUrlPolicy_AllBranches()
    {
        // 1. Array configuration
        var inMemory = new Dictionary<string, string?>
        {
            ["Payment:AllowedReturnOrigins:0"] = "http://localhost:5173",
            ["Payment:AllowedReturnOrigins:1"] = "https://smartparking.vn"
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(inMemory).Build();
        var policy = new ReturnUrlPolicy(config);

        Assert.True(policy.IsAllowed(null));
        Assert.True(policy.IsAllowed(""));
        Assert.True(policy.IsAllowed("http://localhost:5173/return"));
        Assert.True(policy.IsAllowed("https://smartparking.vn/checkout"));
        Assert.False(policy.IsAllowed("https://evil.com/phishing"));
        Assert.False(policy.IsAllowed("ftp://smartparking.vn"));
        Assert.False(policy.IsAllowed("not-a-valid-url"));

        // 2. CSV string config
        var inMemoryCsv = new Dictionary<string, string?>
        {
            ["PAYMENT_ALLOWED_RETURN_ORIGINS"] = "http://localhost:3000, https://app.vn"
        };
        var configCsv = new ConfigurationBuilder().AddInMemoryCollection(inMemoryCsv).Build();
        var policyCsv = new ReturnUrlPolicy(configCsv);
        Assert.True(policyCsv.IsAllowed("http://localhost:3000"));
        Assert.True(policyCsv.IsAllowed("https://app.vn"));
    }

    [Fact]
    public async Task EmailServices_DevMode_AllBranches()
    {
        var mailSettings = new MailSettings
        {
            SenderEmail = "your_email@gmail.com",
            Password = "placeholder_pwd",
            SenderName = "SpaceIn",
            SmtpServer = "smtp.gmail.com",
            Port = 587,
            EnableSsl = true
        };
        var options = Options.Create(mailSettings);

        // WalletEmailService
        var walletEmail = new WalletEmailService(options, NullLogger<WalletEmailService>.Instance);
        await walletEmail.SendPinResetOtpEmailAsync("user@test.com", "User", "123456");
        await walletEmail.SendLowBalanceAlertEmailAsync("user@test.com", "User", 10000m, 50000m);

        // VatInvoiceEmailService
        var vatEmail = new VatInvoiceEmailService(options, NullLogger<VatInvoiceEmailService>.Instance);
        var invoice = VatInvoice.Create("INV1", "C26", Guid.NewGuid(), null, null, "S", "1", "A", "P", "B", "2", "BA", "BE", "BN", 110000m, 0.1m, "Words");
        await vatEmail.SendVatInvoiceEmailAsync(invoice, "<html></html>");

        var receipt = PaymentReceipt.Create("REC1", Guid.NewGuid(), null, null, null, null, 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee);
        await vatEmail.SendReceiptEmailAsync(receipt, "user@test.com", "<html></html>");
    }

    [Fact]
    public async Task ErrorExceptionHandler_And_Middleware_AllBranches()
    {
        var handler = new ErrorExceptionHandler();

        // IAppError
        var (statusNotFound, msgNotFound) = handler.HandleException(new NotFoundException("Item missing"));
        Assert.Equal(StatusCodes.Status404NotFound, statusNotFound);

        // ValidationException
        var valEx = new ValidationException(new[] { new ValidationFailure("Amount", "Amount required") });
        var (statusVal, msgVal) = handler.HandleException(valEx);
        Assert.Equal(StatusCodes.Status400BadRequest, statusVal);

        // KeyNotFoundException
        var (statusKey, msgKey) = handler.HandleException(new KeyNotFoundException("Key not found"));
        Assert.Equal(StatusCodes.Status404NotFound, statusKey);

        // Generic Exception
        var (statusGen, msgGen) = handler.HandleException(new Exception("Generic crash"));
        Assert.Equal(StatusCodes.Status500InternalServerError, statusGen);

        // Middleware coverage
        var middleware = new ExceptionHandlingMiddleware(NullLogger<ExceptionHandlingMiddleware>.Instance);
        var httpContext = new DefaultHttpContext();
        httpContext.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(httpContext, _ => Task.FromException(new BadRequestException("Bad request input")));
        Assert.Equal(StatusCodes.Status400BadRequest, httpContext.Response.StatusCode);

        // Parameterless constructor & InvokeAsync(context)
        var mw2 = new ExceptionHandlingMiddleware();
        await mw2.InvokeAsync(httpContext); // _next is null, early return

        var mw3 = new ExceptionHandlingMiddleware(_ => Task.FromException(new Exception("Fail")), NullLogger<ExceptionHandlingMiddleware>.Instance);
        await mw3.InvokeAsync(httpContext);
        Assert.Equal(StatusCodes.Status500InternalServerError, httpContext.Response.StatusCode);
    }

    private class TestAmountModel
    {
        public decimal Amount { get; set; }
        public string? ReturnUrl { get; set; }
    }

    private class TestAmountValidator : AbstractValidator<TestAmountModel>
    {
        public TestAmountValidator(IReturnUrlPolicy policy)
        {
            RuleFor(x => x.Amount).MustBeVndAmount(5000m, "Min 5000");
            RuleFor(x => x.ReturnUrl).MustBeAllowedReturnUrl(policy);
        }
    }

    [Fact]
    public void PaymentRuleExtensions_And_Exceptions_Branches()
    {
        var mockPolicy = new Mock<IReturnUrlPolicy>();
        mockPolicy.Setup(p => p.IsAllowed("https://good.com")).Returns(true);
        mockPolicy.Setup(p => p.IsAllowed("https://bad.com")).Returns(false);
        var validator = new TestAmountValidator(mockPolicy.Object);

        // Fail min
        var res1 = validator.Validate(new TestAmountModel { Amount = 1000m, ReturnUrl = "https://good.com" });
        Assert.False(res1.IsValid);

        // Fail max
        var res2 = validator.Validate(new TestAmountModel { Amount = 2_000_000_000m, ReturnUrl = "https://good.com" });
        Assert.False(res2.IsValid);

        // Fail whole number
        var res3 = validator.Validate(new TestAmountModel { Amount = 10000.5m, ReturnUrl = "https://good.com" });
        Assert.False(res3.IsValid);

        // Fail return url
        var res4 = validator.Validate(new TestAmountModel { Amount = 50000m, ReturnUrl = "https://bad.com" });
        Assert.False(res4.IsValid);

        // Success
        var res5 = validator.Validate(new TestAmountModel { Amount = 50000m, ReturnUrl = "https://good.com" });
        Assert.True(res5.IsValid);

        // Exceptions constructors
        var nf1 = new NotFoundException(null, "field", "msg");
        Assert.Equal(ErrorCodes.PaymentNotFound, nf1.ErrorCode);
        Assert.Equal("field", nf1.ErrorField);
        Assert.Equal(ErrorKind.NotFound, nf1.Kind);

        var unauth1 = new UnauthorizedException();
        Assert.Equal(PaymentMessages.UnauthorizedAccess, unauth1.Message);
        Assert.Equal(ErrorKind.Unauthorized, unauth1.Kind);
        Assert.Null(unauth1.ErrorField);

        var forb1 = new ForbiddenException();
        Assert.Equal(PaymentMessages.ForbiddenAccess, forb1.Message);
        Assert.Equal(ErrorKind.Forbidden, forb1.Kind);
        Assert.Null(forb1.ErrorField);
    }

    [Fact]
    public async Task ControllerClientIp_And_MiddlewareLogging_Branches()
    {
        var mockSender = new Mock<ISender>();
        var paymentsController = new PaymentsController(mockSender.Object, NullLogger<PaymentsController>.Instance);
        var walletController = new WalletController(mockSender.Object);
        var ct = CancellationToken.None;

        // PaymentsController: RemoteIpAddress null -> 127.0.0.1
        var httpContext1 = new DefaultHttpContext();
        paymentsController.ControllerContext = new ControllerContext { HttpContext = httpContext1 };
        mockSender.Setup(s => s.Send(It.IsAny<CreateVnpayPaymentUrlCommand>(), ct))
            .ReturnsAsync(new CreatePaymentUrlResponseDto(Guid.NewGuid(), "TXN1", "https://vnpay.vn", 10000m, "info"));
        await paymentsController.CreateVnpayPaymentUrl(new CreateVnpayPaymentRequest { Amount = 10000, OrderInfo = "info" }, ct);

        // PaymentsController: X-Forwarded-For whitespace falls through to RemoteIpAddress
        httpContext1.Request.Headers["X-Forwarded-For"] = "   ";
        httpContext1.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.5");
        await paymentsController.CreateVnpayPaymentUrl(new CreateVnpayPaymentRequest { Amount = 10000, OrderInfo = "info" }, ct);

        // WalletController: RemoteIpAddress null -> 127.0.0.1
        var httpContext2 = new DefaultHttpContext();
        httpContext2.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "TestAuth"));
        walletController.ControllerContext = new ControllerContext { HttpContext = httpContext2 };
        mockSender.Setup(s => s.Send(It.IsAny<TopupWalletCommand>(), ct))
            .ReturnsAsync(new TopupWalletResponseDto(Guid.NewGuid(), "Vnpay", 10000m, 50000m, "https://pay.vn", "Success"));
        await walletController.TopupWallet(new TopupWalletRequest { Amount = 10000, PaymentMethod = "Vnpay" }, ct);

        // WalletController: X-Forwarded-For whitespace
        httpContext2.Request.Headers["X-Forwarded-For"] = "   ";
        httpContext2.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.6");
        await walletController.TopupWallet(new TopupWalletRequest { Amount = 10000, PaymentMethod = "Vnpay" }, ct);

        // WalletController: ToggleWalletLock with null request
        mockSender.Setup(s => s.Send(It.IsAny<ToggleWalletLockCommand>(), ct))
            .ReturnsAsync(new WalletDto(Guid.NewGuid(), 50000m, "VND", "Active", false, 50000m, 1000000m, 5000000m, 0m, false, DateTime.UtcNow));
        var toggleNullRes = await walletController.ToggleWalletLock(null, ct);
        Assert.IsType<OkObjectResult>(toggleNullRes);

        // WalletController: ForgotWalletPin without email/name claims
        var httpContextNoEmail = new DefaultHttpContext();
        httpContextNoEmail.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "TestAuth"));
        walletController.ControllerContext = new ControllerContext { HttpContext = httpContextNoEmail };
        mockSender.Setup(s => s.Send(It.IsAny<ForgotWalletPinCommand>(), ct))
            .ReturnsAsync(new ForgotWalletPinResponseDto("Email", "empty", 600, null));
        await walletController.ForgotWalletPin(new ForgotWalletPinRequest { Channel = "Email" }, ct);

        // ErrorExceptionHandler: DbUpdateException & DbUpdateConcurrencyException
        var handler = new ErrorExceptionHandler();
        var dbEx = new DbUpdateException("Database constraint failure");
        var (statusDb, msgDb) = handler.HandleException(dbEx);
        Assert.Equal(StatusCodes.Status400BadRequest, statusDb);
        Assert.Equal(ErrorCodes.CODE_BAD_REQUEST, msgDb.ErrorCode);

        var dbConcEx = new DbUpdateConcurrencyException("Optimistic concurrency failure");
        var (statusConc, msgConc) = handler.HandleException(dbConcEx);
        Assert.Equal(StatusCodes.Status400BadRequest, statusConc);

        // ErrorExceptionHandler: IAppError with ErrorField
        var appErrWithField = new BadRequestException("Invalid format", "ERR_FIELD");
        var (statusField, msgField) = handler.HandleException(appErrWithField);
        Assert.Equal(StatusCodes.Status400BadRequest, statusField);

        // ErrorExceptionHandler: ToCamelCase
        Assert.Equal(string.Empty, ErrorExceptionHandler.ToCamelCase(""));
        Assert.Equal("status", ErrorExceptionHandler.ToCamelCase("status"));
        Assert.Equal("status", ErrorExceptionHandler.ToCamelCase("Status"));

        // ExceptionHandlingMiddleware: logger != null && IsEnabled(LogLevel.Error) == false
        var mockLoggerDisabled = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        mockLoggerDisabled.Setup(l => l.IsEnabled(LogLevel.Error)).Returns(false);
        var mwDisabled = new ExceptionHandlingMiddleware(_ => Task.FromException(new Exception("Err")), mockLoggerDisabled.Object);
        var ctxDisabled = new DefaultHttpContext();
        ctxDisabled.Response.Body = new MemoryStream();
        await mwDisabled.InvokeAsync(ctxDisabled);
        Assert.Equal(StatusCodes.Status500InternalServerError, ctxDisabled.Response.StatusCode);
    }

    [Fact]
    public void SmtpConnectionHelper_ValidateServerCertificate_CoversAllTlsPolicyBranches()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=smtp.gmail.com", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

        Assert.True(SmartParking.Payment.Infrastructure.Common.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), cert, null, SslPolicyErrors.None));
        Assert.True(SmartParking.Payment.Infrastructure.Common.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), cert, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(SmartParking.Payment.Infrastructure.Common.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), cert, null, SslPolicyErrors.RemoteCertificateNameMismatch));
        Assert.False(SmartParking.Payment.Infrastructure.Common.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), cert, null, SslPolicyErrors.RemoteCertificateNotAvailable));
        Assert.False(SmartParking.Payment.Infrastructure.Common.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), null, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }
}
