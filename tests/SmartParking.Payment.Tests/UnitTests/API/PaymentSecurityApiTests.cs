using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.API.RateLimiting;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;
using SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;
using SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Tests.UnitTests.API;

/// <summary>
/// Regression tests for authorization metadata and identity propagation in the Payment API (C2, C5, N10, H19, H21).
/// </summary>
public class PaymentSecurityApiTests
{
    private static readonly string[] AnonymousPaymentActions =
    [
        nameof(PaymentsController.ProcessVnpayIpn),
        nameof(PaymentsController.ProcessVnpayReturn),
        nameof(PaymentsController.ProcessPayosWebhook)
    ];

    [Fact]
    public void PaymentsController_ShouldRequireAuthenticationAtClassLevel()
    {
        typeof(PaymentsController).GetCustomAttribute<AuthorizeAttribute>().Should().NotBeNull();
    }

    [Fact]
    public void PaymentsController_ShouldAllowAnonymousOnlyForGatewayCallbacks()
    {
        var anonymous = typeof(PaymentsController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null)
            .Select(m => m.Name);

        anonymous.Should().BeEquivalentTo(AnonymousPaymentActions);
    }

    [Theory]
    [InlineData(nameof(WalletController.LookupRecipientByPhone))]
    [InlineData(nameof(WalletController.ResolveRecipientQr))]
    public void RecipientLookups_ShouldBeRateLimited(string action)
    {
        var attribute = typeof(WalletController).GetMethod(action)!.GetCustomAttribute<EnableRateLimitingAttribute>();

        attribute.Should().NotBeNull();
        attribute!.PolicyName.Should().Be(RecipientLookupRateLimit.PolicyName);
    }

    [Fact]
    public async Task GetPaymentById_ShouldPassCallerIdentityToQuery()
    {
        var userId = Guid.NewGuid();
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<GetPaymentByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SampleDto());
        var controller = CreatePaymentsController(sender, userId, "User");

        await controller.GetPaymentById(Guid.NewGuid(), CancellationToken.None);

        sender.Verify(s => s.Send(
            It.Is<GetPaymentByIdQuery>(q => q.RequesterId == userId && !q.IsAdmin),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetPayosStatus_ForAdmin_ShouldFlagAdmin()
    {
        var userId = Guid.NewGuid();
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<GetPayosPaymentByOrderCodeQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SampleDto());
        var controller = CreatePaymentsController(sender, userId, "Admin");

        await controller.GetPayosPaymentStatus(123, CancellationToken.None);

        sender.Verify(s => s.Send(
            It.Is<GetPayosPaymentByOrderCodeQuery>(q => q.RequesterId == userId && q.IsAdmin),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("User", false)]
    [InlineData("Admin", true)]
    public async Task Topup_ShouldPassAdminFlagFromRole(string role, bool expectedAdmin)
    {
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<TopupWalletCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TopupWalletResponseDto(Guid.NewGuid(), "Vnpay", 50000m, null, "https://pay", "Pending"));
        var controller = CreateWalletController(sender, Guid.NewGuid(), role);

        await controller.TopupWallet(new TopupWalletRequest { Amount = 50000m, PaymentMethod = "Vnpay" }, CancellationToken.None);

        sender.Verify(s => s.Send(
            It.Is<TopupWalletCommand>(c => c.IsAdmin == expectedAdmin && c.PaymentMethod == "Vnpay"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ToggleLock_ShouldForwardPin()
    {
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<ToggleWalletLockCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((WalletDto)null!);
        var controller = CreateWalletController(sender, Guid.NewGuid(), "User");

        await controller.ToggleWalletLock(new ToggleWalletLockRequest { Lock = false, Pin = "123456" }, CancellationToken.None);

        sender.Verify(s => s.Send(
            It.Is<ToggleWalletLockCommand>(c => c.Lock == false && c.Pin == "123456"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private static PaymentsController CreatePaymentsController(Mock<ISender> sender, Guid userId, string role)
    {
        var controller = new PaymentsController(sender.Object, new Mock<IPublishEndpoint>().Object, NullLogger<PaymentsController>.Instance);
        controller.ControllerContext = new ControllerContext { HttpContext = HttpContextFor(userId, role) };
        return controller;
    }

    private static WalletController CreateWalletController(Mock<ISender> sender, Guid userId, string role)
    {
        var controller = new WalletController(sender.Object, NullLogger<WalletController>.Instance);
        controller.ControllerContext = new ControllerContext { HttpContext = HttpContextFor(userId, role) };
        return controller;
    }

    private static DefaultHttpContext HttpContextFor(Guid userId, string role)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role)
        ], "TestAuth"));
        return httpContext;
    }

    private static PaymentTransactionDto SampleDto() => new(
        Guid.NewGuid(), "REF", null, Guid.NewGuid(), 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee,
        PaymentStatus.Pending, "info", null, null, null, null, null, null, null, DateTime.UtcNow, null);
}
