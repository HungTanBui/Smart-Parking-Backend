using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.InvoiceAudits.Commands.RecordInvoiceAudit;
using SmartParking.Payment.Application.Features.InvoiceAudits.Queries.GetInvoiceAuditLogs;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Receipts.Commands.CancelReceipt;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptByPaymentId;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceHtmlByPaymentId;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Tests.UnitTests.API;

/// <summary>
/// Regression tests for F1: receipts, VAT invoices and the invoice audit trail were anonymous and not owner-checked.
/// </summary>
public class ReceiptVatSecurityApiTests
{
    [Theory]
    [InlineData(typeof(ReceiptsController))]
    [InlineData(typeof(VatInvoicesController))]
    public void Controllers_RequireAuthentication_AndHaveNoAnonymousActions(Type controller)
    {
        controller.GetCustomAttribute<AuthorizeAttribute>().Should().NotBeNull();
        controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null)
            .Should().BeEmpty();
    }

    [Fact]
    public async Task GetReceipt_OtherUser_Returns404_WithoutReadingReceipt()
    {
        var sender = SenderWherePaymentVisible(false);
        var controller = Receipts(sender, "User");

        await FluentActions.Awaiting(() => controller.GetReceipt(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
        sender.Verify(s => s.Send(It.IsAny<GetReceiptByPaymentIdQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetReceipt_Owner_Returns200_AndChecksOwnershipWithCallerId()
    {
        var userId = Guid.NewGuid();
        var sender = SenderWherePaymentVisible(true);
        sender.Setup(s => s.Send(It.IsAny<GetReceiptByPaymentIdQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync((PaymentReceiptDto)null!);
        var controller = Receipts(sender, "User", userId);

        var result = await controller.GetReceipt(Guid.NewGuid(), CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        sender.Verify(s => s.Send(It.Is<GetPaymentByIdQuery>(q => q.RequesterId == userId && !q.IsAdmin), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetReceiptHtml_OtherUser_Returns404_WithoutIssuingReceipt()
    {
        var sender = SenderWherePaymentVisible(false);

        await FluentActions.Awaiting(() => Receipts(sender, "User").GetReceiptHtml(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
        sender.Verify(s => s.Send(It.IsAny<GetReceiptHtmlByPaymentIdQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateReceipt_OtherUser_Returns404()
    {
        await FluentActions.Awaiting(() => Receipts(SenderWherePaymentVisible(false), "User").CreateReceipt(Guid.NewGuid(), null, CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Staff")]
    [InlineData("Manager")]
    public async Task CancelReceipt_NonAdmin_Returns403(string role)
    {
        var sender = SenderWherePaymentVisible(true);

        await FluentActions.Awaiting(() => Receipts(sender, role).CancelReceipt(Guid.NewGuid(), new CancelReceiptRequest { CancellationReason = "test reason" }, CancellationToken.None))
            .Should().ThrowAsync<ForbiddenException>();
        sender.Verify(s => s.Send(It.IsAny<CancelReceiptCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CancelReceipt_Admin_IsSent()
    {
        var sender = SenderWherePaymentVisible(true);
        sender.Setup(s => s.Send(It.IsAny<CancelReceiptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((PaymentReceiptDto)null!);

        var result = await Receipts(sender, "Admin").CancelReceipt(Guid.NewGuid(), new CancelReceiptRequest { CancellationReason = "test reason" }, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task GetVatInvoice_OtherUser_Returns404()
    {
        var sender = SenderWherePaymentVisible(false);

        await FluentActions.Awaiting(() => Vat(sender, "User").GetVatInvoice(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
        sender.Verify(s => s.Send(It.IsAny<GetVatInvoiceByPaymentIdQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetVatInvoiceHtml_OtherUser_Returns404()
    {
        var sender = SenderWherePaymentVisible(false);

        await FluentActions.Awaiting(() => Vat(sender, "User").GetVatInvoiceHtml(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
        sender.Verify(s => s.Send(It.IsAny<GetVatInvoiceHtmlByPaymentIdQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateVatInvoice_OtherUser_Returns404()
    {
        await FluentActions.Awaiting(() => Vat(SenderWherePaymentVisible(false), "User").CreateVatInvoice(Guid.NewGuid(), new CreateVatInvoiceRequest(), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetVatInvoice_Admin_PassesAdminFlag_AndReturns200()
    {
        var sender = SenderWherePaymentVisible(true);
        sender.Setup(s => s.Send(It.IsAny<GetVatInvoiceByPaymentIdQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync((VatInvoiceDto)null!);

        var result = await Vat(sender, "Admin").GetVatInvoice(Guid.NewGuid(), CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        sender.Verify(s => s.Send(It.Is<GetPaymentByIdQuery>(q => q.IsAdmin), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AuditLogs_NonAdmin_Returns403_ForReadAndWrite()
    {
        var sender = SenderWherePaymentVisible(true);
        var controller = Vat(sender, "User");

        await FluentActions.Awaiting(() => controller.GetInvoiceAuditLogs(null, null, null, 1, 20, CancellationToken.None))
            .Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => controller.RecordInvoiceAudit(new RecordInvoiceAuditRequest(), CancellationToken.None))
            .Should().ThrowAsync<ForbiddenException>();
        sender.Verify(s => s.Send(It.IsAny<GetInvoiceAuditLogsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
        sender.Verify(s => s.Send(It.IsAny<RecordInvoiceAuditCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AuditLogs_Admin_CanRead()
    {
        var sender = SenderWherePaymentVisible(true);
        sender.Setup(s => s.Send(It.IsAny<GetInvoiceAuditLogsQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync((PagedInvoiceAuditLogsDto)null!);

        var result = await Vat(sender, "Admin").GetInvoiceAuditLogs(null, null, null, 1, 20, CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
    }

    [Theory]
    [InlineData("Staff", true, false)]
    [InlineData("Manager", false, true)]
    public async Task GetReceipt_ForStaffOrManager_ForwardsRoleFlagsToPaymentAccessCheck(string role, bool expectedStaff, bool expectedManager)
    {
        var userId = Guid.NewGuid();
        var sender = SenderWherePaymentVisible(true);
        sender.Setup(s => s.Send(It.IsAny<GetReceiptByPaymentIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentReceiptDto)null!);

        var result = await Receipts(sender, role, userId).GetReceipt(Guid.NewGuid(), CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        sender.Verify(s => s.Send(
            It.Is<GetPaymentByIdQuery>(q =>
                q.RequesterId == userId &&
                !q.IsAdmin &&
                q.IsStaff == expectedStaff &&
                q.IsManager == expectedManager),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void SwaggerProgramSource_ShouldPassOpenApiDocumentIntoSecuritySchemeReference()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SmartParkingSystem.slnx")))
        {
            dir = dir.Parent;
        }

        dir.Should().NotBeNull("solution root must be discoverable from test output directory");
        var apiProgramPath = Path.Combine(dir!.FullName, "src", "Services", "Payment", "SmartParking.Payment.API", "Program.cs");

        File.Exists(apiProgramPath).Should().BeTrue();
        var source = File.ReadAllText(apiProgramPath);
        source.Should().Contain("AddSecurityDefinition(\"Bearer\"");
        source.Should().Contain("new Microsoft.OpenApi.OpenApiSecuritySchemeReference(\"Bearer\", doc)");
    }

    private static Mock<ISender> SenderWherePaymentVisible(bool visible)
    {
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<GetPaymentByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(visible
                ? new PaymentTransactionDto(Guid.NewGuid(), "REF", null, Guid.NewGuid(), 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee,
                    PaymentStatus.Completed, "info", null, null, null, null, null, null, null, DateTime.UtcNow, null)
                : null);
        return sender;
    }

    private static ReceiptsController Receipts(Mock<ISender> sender, string role, Guid? userId = null) =>
        new(sender.Object) { ControllerContext = new ControllerContext { HttpContext = HttpContextFor(userId ?? Guid.NewGuid(), role) } };

    private static VatInvoicesController Vat(Mock<ISender> sender, string role) =>
        new(sender.Object) { ControllerContext = new ControllerContext { HttpContext = HttpContextFor(Guid.NewGuid(), role) } };

    private static DefaultHttpContext HttpContextFor(Guid userId, string role)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Role, role)
        ], "TestAuth"));
        return httpContext;
    }
}
