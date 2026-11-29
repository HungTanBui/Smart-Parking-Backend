using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.ResendVatInvoiceEmail;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.Tests.UnitTests.API;

public class VatInvoicesControllerResendTests
{
    [Fact]
    public async Task ResendVatInvoiceEmail_WhenAuthorized_ShouldCallEnsureCanViewAndSendCommand()
    {
        var sender = new Mock<ISender>();
        var userId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var paymentDto = new PaymentTransactionDto(
            paymentId, "REF_1", null, userId, 55000m,
            PaymentMethod.Vnpay, PaymentType.SessionFee, PaymentStatus.Completed,
            "Do xe", null, null, null, null, null, DateTime.UtcNow, null, DateTime.UtcNow, null);
        var invoiceDto = new VatInvoiceDto(
            Guid.NewGuid(), "0000001", "1C26TMM", InvoiceType.Corporate, paymentId, null, userId,
            "Seller", "0318999888", "Addr", "1900", "Buyer Co", "0312345678", "Buyer Addr", "buyer@example.com",
            "Nguyen A", null, null, 50000m, 0.10m, 5000m, 55000m, "Nam muoi lam nghin dong",
            VatInvoiceStatus.Issued, DateTime.UtcNow, $"/api/v1/payments/{paymentId}/vat-invoice/html");

        sender.Setup(s => s.Send(It.Is<GetPaymentByIdQuery>(q => q.PaymentId == paymentId && q.RequesterId == userId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(paymentDto);
        sender.Setup(s => s.Send(It.Is<ResendVatInvoiceEmailCommand>(c => c.PaymentId == paymentId && c.ActorId == userId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoiceDto);

        var controller = BuildController(sender.Object, userId);

        var result = await controller.ResendVatInvoiceEmail(paymentId, CancellationToken.None);

        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        var envelope = ok.Value.As<ApiResponse<VatInvoiceDto>>();
        envelope.Success.Should().BeTrue();
        envelope.Message.Should().Be(PaymentMessages.VatInvoiceResentSuccess);
        envelope.Data!.PaymentId.Should().Be(paymentId);
    }

    [Fact]
    public async Task ResendVatInvoiceEmail_WhenPaymentNotVisible_ShouldThrowNotFoundWithoutSendingCommand()
    {
        var sender = new Mock<ISender>();
        var paymentId = Guid.NewGuid();
        sender.Setup(s => s.Send(It.IsAny<GetPaymentByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransactionDto?)null);

        var controller = BuildController(sender.Object, Guid.NewGuid());

        var act = () => controller.ResendVatInvoiceEmail(paymentId, CancellationToken.None);

        (await act.Should().ThrowAsync<NotFoundException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_PAYMENT_NOT_FOUND);
        sender.Verify(s => s.Send(It.IsAny<ResendVatInvoiceEmailCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static VatInvoicesController BuildController(ISender sender, Guid userId)
    {
        var controller = new VatInvoicesController(sender);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Email, "actor@example.com")
            }, "test"))
        };
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
        httpContext.Request.Headers.UserAgent = "TestAgent";
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }
}
