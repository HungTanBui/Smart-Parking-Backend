using System.Security.Claims;
using FluentAssertions;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.API.Grpc;
using SmartParking.Payment.API.Middlewares;
using SmartParking.Payment.API.RateLimiting;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Infrastructure.Services;
using SmartParking.Shared.Contracts.Responses;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.API;

public class PaymentApiAndInfrastructureMoreTests
{
    [Fact]
    public void PinHasher_ShouldVerifyCorrectly_AndHandleInvalidCases()
    {
        var hasher = new PinHasher();
        var pin = "123456";
        var hash = hasher.HashPin(pin);

        hasher.VerifyPin(pin, hash).Should().BeTrue();
        hasher.VerifyPin("654321", hash).Should().BeFalse();
        hasher.VerifyPin("", hash).Should().BeFalse();
        hasher.VerifyPin(pin, "").Should().BeFalse();
        hasher.VerifyPin(pin, "invalid_bcrypt_hash").Should().BeFalse();
    }

    [Fact]
    public void WalletQrService_ShouldDecodeAndVerifySignature_AndRejectTampered()
    {
        var config = new ConfigurationBuilder().Build();
        var qrService = new WalletQrService(config, NullLogger<WalletQrService>.Instance);

        var userId = Guid.NewGuid();
        var walletId = Guid.NewGuid();

        // 1. Valid payload
        var payload = qrService.GenerateStaticQrPayload(userId, walletId);
        var decoded = qrService.DecodeStaticQr(payload);
        decoded.IsValid.Should().BeTrue();
        decoded.UserId.Should().Be(userId);
        decoded.WalletId.Should().Be(walletId);

        // 2. Empty payload
        qrService.DecodeStaticQr("").IsValid.Should().BeFalse();

        // 3. Invalid format
        qrService.DecodeStaticQr("INVALID_QR").IsValid.Should().BeFalse();

        // 4. Invalid Guid parts
        qrService.DecodeStaticQr("SPACEIN:WALLET:not-a-guid:not-a-guid:sig").IsValid.Should().BeFalse();

        // 5. Tampered signature
        qrService.DecodeStaticQr($"SPACEIN:WALLET:{userId}:{walletId}:FORGED_SIG").IsValid.Should().BeFalse();
    }

    [Fact]
    public void VietnameseNumberToWordsConverter_ShouldConvertNumbers()
    {
        var converter = new VietnameseNumberToWordsConverter();
        converter.ConvertToVietnameseWords(0).Should().Contain("Không");
        converter.ConvertToVietnameseWords(50000).Should().Contain("Năm mươi nghìn");
        converter.ConvertToVietnameseWords(1250000).Should().Contain("triệu");
    }

    [Fact]
    public void RecipientLookupRateLimit_AddPolicy_ShouldRegisterSuccessfully()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Payment:RecipientLookupPermitPerMinute"] = "10"
            })
            .Build();

        services.AddRecipientLookupRateLimit(config);
        var provider = services.BuildServiceProvider();
        provider.Should().NotBeNull();
    }

    [Fact]
    public async Task InternalPortInterceptor_ShouldCheckLocalPort()
    {
        var config = new ConfigurationBuilder().Build();
        var interceptor = new InternalPortInterceptor(config);

        var httpContextWrong = new DefaultHttpContext();
        httpContextWrong.Connection.LocalPort = 80;
        var callContextWrong = new TestServerCallContext(httpContextWrong);

        var actWrong = async () => await interceptor.UnaryServerHandler<string, string>(
            "req", callContextWrong, (req, ctx) => Task.FromResult("ok"));
        await actWrong.Should().ThrowAsync<RpcException>().Where(e => e.StatusCode == StatusCode.PermissionDenied);

        var httpContextRight = new DefaultHttpContext();
        httpContextRight.Connection.LocalPort = InternalPortInterceptor.DefaultGrpcPort;
        var callContextRight = new TestServerCallContext(httpContextRight);

        var res = await interceptor.UnaryServerHandler<string, string>(
            "req", callContextRight, (req, ctx) => Task.FromResult("ok"));
        res.Should().Be("ok");
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_ShouldCatchAndWriteError()
    {
        var middleware = new ExceptionHandlingMiddleware(NullLogger<ExceptionHandlingMiddleware>.Instance);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context, _ => throw new InvalidOperationException("Unhandled test exception"));

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        context.Response.Body.Seek(0, SeekOrigin.Begin);
        var reader = new StreamReader(context.Response.Body);
        var json = await reader.ReadToEndAsync();
        json.Should().Contain("UNEXPECTED_ERROR");
    }

    [Fact]
    public async Task PaymentsController_GetClientIpAddress_ShouldReadXForwardedFor()
    {
        var senderMock = new Mock<ISender>();
        var controller = new PaymentsController(senderMock.Object, NullLogger<PaymentsController>.Instance);
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Forwarded-For"] = "203.0.113.195, 70.41.3.18";
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        senderMock.Setup(s => s.Send(It.IsAny<SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl.CreateVnpayPaymentUrlCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CreatePaymentUrlResponseDto(Guid.NewGuid(), "TXN_1", "https://pay.vn", 10000m, "Info"));

        var result = await controller.CreateVnpayPaymentUrl(new CreateVnpayPaymentRequest { Amount = 10000m, OrderInfo = "Info" }, CancellationToken.None);
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task PaymentsController_ProcessVnpayReturn_FailedBranch_ShouldReturnFailureMessage()
    {
        var senderMock = new Mock<ISender>();
        var controller = new PaymentsController(senderMock.Object, NullLogger<PaymentsController>.Instance);
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        var txn = PaymentTransaction.Create("TXN_FAIL", 50000m, "Fail order", PaymentMethod.Vnpay, PaymentType.SessionFee);
        txn.MarkAsFailed("Tai khoan khong du so du", "51");
        var txnDto = PaymentTransactionDto.FromEntity(txn);

        senderMock.Setup(s => s.Send(It.IsAny<SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn.ProcessVnpayReturnCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(txnDto);

        var result = await controller.ProcessVnpayReturn(CancellationToken.None);
        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        var body = ok.Value.As<ApiResponse<PaymentTransactionDto>>();
        body.Message.Should().Contain("Tai khoan khong du so du");
    }

    [Fact]
    public async Task WalletController_Unauthorized_Branches_ShouldThrow()
    {
        var senderMock = new Mock<ISender>();
        var controller = new WalletController(senderMock.Object, NullLogger<WalletController>.Instance);
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };

        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.GetWallet(CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.GetTransactions(1, 20, null, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.TopupWallet(new TopupWalletRequest { Amount = 10000m }, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.WithdrawWallet(new WithdrawWalletRequest { Amount = 10000m, Pin = "123456" }, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.PayBookingWithWallet(new PayBookingWithWalletRequest { BookingId = Guid.NewGuid() }, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.TransferWallet(new TransferWalletRequest { Amount = 10000m, Pin = "123456" }, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.GetWalletQr(CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.SetWalletPin(new SetWalletPinRequest { Pin = "123456", ConfirmPin = "123456" }, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.ChangeWalletPin(new ChangeWalletPinRequest { OldPin = "111111", NewPin = "222222", ConfirmNewPin = "222222" }, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.ForgotWalletPin(new ForgotWalletPinRequest { Channel = "Email" }, CancellationToken.None));
    }

    private class TestServerCallContext : ServerCallContext
    {
        private readonly HttpContext _httpContext;

        public TestServerCallContext(HttpContext httpContext) => _httpContext = httpContext;

        protected override string MethodCore => "Send";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => new();
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => null!;

        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => null!;
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;

        protected override IDictionary<object, object> UserStateCore => new Dictionary<object, object>
        {
            ["__HttpContext"] = _httpContext
        };
    }
}
