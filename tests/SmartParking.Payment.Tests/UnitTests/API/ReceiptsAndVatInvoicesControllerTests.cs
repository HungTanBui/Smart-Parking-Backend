using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.InvoiceAudits.Commands.RecordInvoiceAudit;
using SmartParking.Payment.Application.Features.InvoiceAudits.Queries.GetInvoiceAuditLogs;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Receipts.Commands.CancelReceipt;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptByPaymentId;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceHtmlByPaymentId;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.API;

public class ReceiptsAndVatInvoicesControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly ReceiptsController _receiptsController;
    private readonly VatInvoicesController _invoicesController;

    public ReceiptsAndVatInvoicesControllerTests()
    {
        _receiptsController = new ReceiptsController(_senderMock.Object);
        _invoicesController = new VatInvoicesController(_senderMock.Object);

        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("127.0.0.1");
        httpContext.Request.Headers.UserAgent = "Mozilla/5.0 Unit-Test-Browser";

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Name, "testuser@smartparking.vn"),
            // Happy-path tests: an admin passes the owner check and the admin-only actions (F1).
            new Claim(ClaimTypes.Role, "Admin")
        };
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));

        _receiptsController.ControllerContext = new ControllerContext { HttpContext = httpContext };
        _invoicesController.ControllerContext = new ControllerContext { HttpContext = httpContext };

        _senderMock.Setup(s => s.Send(It.IsAny<GetPaymentByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentTransactionDto(Guid.NewGuid(), "REF", null, Guid.NewGuid(), 30000m, PaymentMethod.Vnpay,
                PaymentType.SessionFee, PaymentStatus.Completed, "info", null, null, null, null, null, null, null, DateTime.UtcNow, null));
    }

    [Fact]
    public async Task ReceiptsController_CreateReceipt_ShouldReturnOkWithApiResponse()
    {
        var paymentId = Guid.NewGuid();
        var request = new CreateReceiptRequest
        {
            PayerName = "Nguyen Van A",
            LicensePlate = "51A-123.45",
            ParkingLotName = "Bãi xe Landmark 81"
        };

        var receiptDto = new PaymentReceiptDto(
            Id: Guid.NewGuid(),
            ReceiptNumber: "REC2026111000001",
            PaymentId: paymentId,
            TransactionReference: "VNPAY_1",
            OrderReferenceId: "ORDER_1",
            UserId: null,
            PayerName: request.PayerName,
            LicensePlate: request.LicensePlate,
            Amount: 30000m,
            PaymentMethod: PaymentMethod.Vnpay,
            PaymentType: PaymentType.SessionFee,
            Status: ReceiptStatus.Issued,
            IssuedAtUtc: DateTime.UtcNow,
            ParkingLotName: request.ParkingLotName,
            Notes: null,
            ReceiptUrl: $"/api/v1/payments/{paymentId}/receipt/html");

        _senderMock.Setup(x => x.Send(It.Is<CreateReceiptCommand>(c => c.PaymentId == paymentId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(receiptDto);

        var response = await _receiptsController.CreateReceipt(paymentId, request, CancellationToken.None);

        var okResult = response.Should().BeOfType<OkObjectResult>().Subject;
        var apiResponse = okResult.Value.Should().BeOfType<ApiResponse<PaymentReceiptDto>>().Subject;
        apiResponse.Success.Should().BeTrue();
        apiResponse.Data!.ReceiptNumber.Should().Be("REC2026111000001");
        apiResponse.Message.Should().Be(PaymentMessages.ReceiptCreatedSuccess);
    }

    [Fact]
    public async Task ReceiptsController_CancelReceipt_ShouldReturnOkWithApiResponse()
    {
        var paymentId = Guid.NewGuid();
        var request = new CancelReceiptRequest
        {
            CancellationReason = "Giao dịch hoàn tiền"
        };

        var receiptDto = new PaymentReceiptDto(
            Id: Guid.NewGuid(),
            ReceiptNumber: "REC2026111000001",
            PaymentId: paymentId,
            TransactionReference: "VNPAY_1",
            OrderReferenceId: "ORDER_1",
            UserId: null,
            PayerName: "Nguyen Van A",
            LicensePlate: "51A-123.45",
            Amount: 30000m,
            PaymentMethod: PaymentMethod.Vnpay,
            PaymentType: PaymentType.SessionFee,
            Status: ReceiptStatus.Cancelled,
            IssuedAtUtc: DateTime.UtcNow,
            ParkingLotName: "Bãi xe Landmark",
            Notes: "Cancel reason: Giao dịch hoàn tiền",
            ReceiptUrl: $"/api/v1/payments/{paymentId}/receipt/html");

        _senderMock.Setup(x => x.Send(It.Is<CancelReceiptCommand>(c => c.PaymentId == paymentId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(receiptDto);

        var response = await _receiptsController.CancelReceipt(paymentId, request, CancellationToken.None);

        var okResult = response.Should().BeOfType<OkObjectResult>().Subject;
        var apiResponse = okResult.Value.Should().BeOfType<ApiResponse<PaymentReceiptDto>>().Subject;
        apiResponse.Success.Should().BeTrue();
        apiResponse.Data!.Status.Should().Be(ReceiptStatus.Cancelled);
        apiResponse.Message.Should().Be(PaymentMessages.ReceiptCancelledSuccess);
    }

    [Fact]
    public async Task ReceiptsController_GetReceipt_ShouldReturnOkWithApiResponse()
    {
        var paymentId = Guid.NewGuid();
        var receiptDto = new PaymentReceiptDto(
            Id: Guid.NewGuid(),
            ReceiptNumber: "REC2026111000001",
            PaymentId: paymentId,
            TransactionReference: "VNPAY_1",
            OrderReferenceId: "ORDER_1",
            UserId: null,
            PayerName: "Nguyen Van A",
            LicensePlate: "51A-123.45",
            Amount: 30000m,
            PaymentMethod: PaymentMethod.Vnpay,
            PaymentType: PaymentType.SessionFee,
            Status: ReceiptStatus.Issued,
            IssuedAtUtc: DateTime.UtcNow,
            ParkingLotName: "Bãi xe Landmark",
            Notes: null,
            ReceiptUrl: $"/api/v1/payments/{paymentId}/receipt/html");

        _senderMock.Setup(x => x.Send(It.Is<GetReceiptByPaymentIdQuery>(q => q.PaymentId == paymentId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(receiptDto);

        var response = await _receiptsController.GetReceipt(paymentId, CancellationToken.None);

        var okResult = response.Should().BeOfType<OkObjectResult>().Subject;
        var apiResponse = okResult.Value.Should().BeOfType<ApiResponse<PaymentReceiptDto>>().Subject;
        apiResponse.Success.Should().BeTrue();
        apiResponse.Data!.ReceiptNumber.Should().Be("REC2026111000001");
        apiResponse.Message.Should().Be(PaymentMessages.ReceiptRetrievedSuccess);
    }

    [Fact]
    public async Task ReceiptsController_GetReceiptHtml_ShouldReturnContentResultWithHtml()
    {
        var paymentId = Guid.NewGuid();
        var htmlContent = "<html><body>80mm Receipt Content</body></html>";

        _senderMock.Setup(x => x.Send(It.Is<GetReceiptHtmlByPaymentIdQuery>(q => q.PaymentId == paymentId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(htmlContent);

        var response = await _receiptsController.GetReceiptHtml(paymentId, CancellationToken.None);

        var contentResult = response.Should().BeOfType<ContentResult>().Subject;
        contentResult.ContentType.Should().Be("text/html; charset=utf-8");
        contentResult.Content.Should().Be(htmlContent);
    }

    [Fact]
    public async Task VatInvoicesController_CreateVatInvoice_ShouldReturnOkWithApiResponse()
    {
        var paymentId = Guid.NewGuid();
        var request = new CreateVatInvoiceRequest
        {
            BuyerCompanyName = "CTY ABC",
            BuyerTaxCode = "0312345678",
            BuyerAddress = "123 Lê Lợi, Q1",
            BuyerEmail = "billing@abc.com",
            VatRate = 0.08m
        };

        var invoiceDto = new VatInvoiceDto(
            Id: Guid.NewGuid(),
            InvoiceNumber: "0000001",
            InvoiceSerial: "1C26TMM",
            PaymentId: paymentId,
            ReceiptId: null,
            UserId: null,
            SellerName: "CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM",
            SellerTaxCode: "0318999888",
            SellerAddress: "TP. Thủ Đức",
            SellerPhone: "1900 8888",
            BuyerCompanyName: request.BuyerCompanyName,
            BuyerTaxCode: request.BuyerTaxCode,
            BuyerAddress: request.BuyerAddress,
            BuyerEmail: request.BuyerEmail,
            BuyerName: null,
            PreTaxAmount: 100000m,
            VatRate: 0.08m,
            VatAmount: 8000m,
            TotalAmount: 108000m,
            AmountInWords: "Một trăm linh tám nghìn đồng chẵn.",
            Status: VatInvoiceStatus.Issued,
            IssuedAtUtc: DateTime.UtcNow,
            InvoiceUrl: $"/api/v1/payments/{paymentId}/vat-invoice/html");

        _senderMock.Setup(x => x.Send(It.Is<CreateVatInvoiceCommand>(c => c.PaymentId == paymentId && c.BuyerTaxCode == request.BuyerTaxCode), It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoiceDto);

        var response = await _invoicesController.CreateVatInvoice(paymentId, request, CancellationToken.None);

        var okResult = response.Should().BeOfType<OkObjectResult>().Subject;
        var apiResponse = okResult.Value.Should().BeOfType<ApiResponse<VatInvoiceDto>>().Subject;
        apiResponse.Success.Should().BeTrue();
        apiResponse.Data!.InvoiceNumber.Should().Be("0000001");
        apiResponse.Message.Should().Be(PaymentMessages.VatInvoiceCreatedSuccess);
    }

    [Fact]
    public async Task VatInvoicesController_GetVatInvoiceHtml_ShouldReturnContentResultWithHtml()
    {
        var paymentId = Guid.NewGuid();
        var htmlContent = "<html><body>Official Circular 78 VAT Invoice</body></html>";

        _senderMock.Setup(x => x.Send(It.Is<GetVatInvoiceHtmlByPaymentIdQuery>(q => q.PaymentId == paymentId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(htmlContent);

        var response = await _invoicesController.GetVatInvoiceHtml(paymentId, CancellationToken.None);

        var contentResult = response.Should().BeOfType<ContentResult>().Subject;
        contentResult.ContentType.Should().Be("text/html; charset=utf-8");
        contentResult.Content.Should().Be(htmlContent);
    }

    [Fact]
    public async Task VatInvoicesController_RecordInvoiceAudit_ShouldReturnOkWithApiResponse()
    {
        var paymentId = Guid.NewGuid();
        var request = new RecordInvoiceAuditRequest
        {
            Action = InvoiceAuditAction.ViewReceiptHtml,
            PaymentId = paymentId,
            Details = "In biên lai tại trạm kiểm soát ra"
        };

        var auditDto = new InvoiceAuditLogDto(
            Id: Guid.NewGuid(),
            InvoiceId: null,
            PaymentId: paymentId,
            Action: InvoiceAuditAction.ViewReceiptHtml,
            ActionName: InvoiceAuditAction.ViewReceiptHtml.ToString(),
            ActorId: null,
            ActorEmail: "gate@smartparking.vn",
            IpAddress: "192.168.1.50",
            UserAgent: "POS-Barrier-1",
            Details: request.Details,
            TimestampUtc: DateTime.UtcNow);

        _senderMock.Setup(x => x.Send(It.Is<RecordInvoiceAuditCommand>(c => c.PaymentId == paymentId && c.Action == request.Action), It.IsAny<CancellationToken>()))
            .ReturnsAsync(auditDto);

        var response = await _invoicesController.RecordInvoiceAudit(request, CancellationToken.None);

        var okResult = response.Should().BeOfType<OkObjectResult>().Subject;
        var apiResponse = okResult.Value.Should().BeOfType<ApiResponse<InvoiceAuditLogDto>>().Subject;
        apiResponse.Success.Should().BeTrue();
        apiResponse.Data!.Action.Should().Be(InvoiceAuditAction.ViewReceiptHtml);
        apiResponse.Message.Should().Be(PaymentMessages.InvoiceAuditRecordedSuccess);
    }

    [Fact]
    public async Task VatInvoicesController_GetInvoiceAuditLogs_ShouldReturnPagedResponse()
    {
        var pagedResult = new PagedInvoiceAuditLogsDto(
            Items: new List<InvoiceAuditLogDto>(),
            TotalCount: 0,
            Page: 1,
            PageSize: 20);

        _senderMock.Setup(x => x.Send(It.IsAny<GetInvoiceAuditLogsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pagedResult);

        var response = await _invoicesController.GetInvoiceAuditLogs(null, null, null, 1, 20, CancellationToken.None);

        var okResult = response.Should().BeOfType<OkObjectResult>().Subject;
        var apiResponse = okResult.Value.Should().BeOfType<ApiResponse<PagedInvoiceAuditLogsDto>>().Subject;
        apiResponse.Success.Should().BeTrue();
        apiResponse.Message.Should().Be(PaymentMessages.InvoiceAuditsRetrievedSuccess);
    }
}
