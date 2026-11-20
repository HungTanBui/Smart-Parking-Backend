using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Payment.API.Controllers.Base;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.InvoiceAudits.Commands.RecordInvoiceAudit;
using SmartParking.Payment.Application.Features.InvoiceAudits.Queries.GetInvoiceAuditLogs;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceHtmlByPaymentId;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.API.Controllers;

/// <summary>
/// Controller for issuing, retrieving, and inspecting electronic VAT invoices and audit trails.
/// </summary>
[ApiController]
[Route("api/v1/payments")]
[Authorize]
public class VatInvoicesController : ApiControllerBase
{
    public VatInvoicesController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Issues an electronic VAT invoice (Corporate or Individual, 10% VAT) for a completed service payment transaction.
    /// Idempotent: repeated calls with the same classification return the existing VAT invoice without duplicating.
    /// </summary>
    /// <param name="paymentId">Payment transaction GUID.</param>
    /// <param name="request">Buyer classification and billing details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created or existing VAT invoice details.</returns>
    [HttpPost("{paymentId:guid}/vat-invoice")]
    [ProducesResponseType(typeof(ApiResponse<VatInvoiceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateVatInvoice(
        Guid paymentId,
        [FromBody] CreateVatInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureCanViewPaymentAsync(paymentId, cancellationToken);

        var actorId = GetUserId();
        var actorEmail = GetUserEmail() ?? User.Identity?.Name;
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();

        var command = new CreateVatInvoiceCommand(
            PaymentId: paymentId,
            BuyerCompanyName: request.BuyerCompanyName,
            BuyerTaxCode: request.BuyerTaxCode,
            BuyerAddress: request.BuyerAddress,
            BuyerEmail: request.BuyerEmail,
            BuyerName: request.BuyerName,
            InvoiceType: request.InvoiceType,
            BuyerPhone: request.BuyerPhone,
            BuyerCitizenId: request.BuyerCitizenId,
            ActorId: actorId,
            ActorEmail: actorEmail,
            IpAddress: ipAddress,
            UserAgent: userAgent);

        var result = await Sender.Send(command, cancellationToken);

        return Ok(ApiResponse<VatInvoiceDto>.Ok(result, PaymentMessages.VatInvoiceCreatedSuccess));
    }

    /// <summary>
    /// Retrieves JSON structured VAT invoice details by payment transaction ID.
    /// </summary>
    /// <param name="paymentId">Payment transaction GUID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>VAT invoice DTO.</returns>
    [HttpGet("{paymentId:guid}/vat-invoice")]
    [ProducesResponseType(typeof(ApiResponse<VatInvoiceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVatInvoice(Guid paymentId, CancellationToken cancellationToken)
    {
        await EnsureCanViewPaymentAsync(paymentId, cancellationToken);

        var query = new GetVatInvoiceByPaymentIdQuery(paymentId);
        var result = await Sender.Send(query, cancellationToken);

        return Ok(ApiResponse<VatInvoiceDto>.Ok(result!, PaymentMessages.VatInvoiceRetrievedSuccess));
    }

    /// <summary>
    /// Renders and returns the official electronic VAT invoice in HTML format conforming to Circular 78/2021/TT-BTC.
    /// </summary>
    /// <param name="paymentId">Payment transaction GUID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>HTML representation of the electronic VAT invoice.</returns>
    [HttpGet("{paymentId:guid}/vat-invoice/html")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVatInvoiceHtml(Guid paymentId, CancellationToken cancellationToken)
    {
        await EnsureCanViewPaymentAsync(paymentId, cancellationToken);

        var actorId = GetUserId();
        var actorEmail = GetUserEmail() ?? User.Identity?.Name;
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();

        var query = new GetVatInvoiceHtmlByPaymentIdQuery(paymentId, actorId, actorEmail, ipAddress, userAgent);
        var html = await Sender.Send(query, cancellationToken);

        return Content(html, "text/html; charset=utf-8");
    }

    /// <summary>
    /// Records an immutable audit log entry for invoice or receipt related operations.
    /// </summary>
    /// <param name="request">Audit event parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created audit log entry DTO.</returns>
    [HttpPost("invoices/audit-logs")]
    [ProducesResponseType(typeof(ApiResponse<InvoiceAuditLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RecordInvoiceAudit(
        [FromBody] RecordInvoiceAuditRequest request,
        CancellationToken cancellationToken)
    {
        // The audit trail is evidence; letting customers write or read it would defeat its purpose.
        EnsureAdmin();

        var actorId = GetUserId();
        var actorEmail = GetUserEmail() ?? User.Identity?.Name;
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();

        var command = new RecordInvoiceAuditCommand(
            Action: request.Action,
            PaymentId: request.PaymentId,
            InvoiceId: request.InvoiceId,
            Details: request.Details,
            ActorId: actorId,
            ActorEmail: actorEmail,
            IpAddress: ipAddress,
            UserAgent: userAgent);

        var result = await Sender.Send(command, cancellationToken);

        return Ok(ApiResponse<InvoiceAuditLogDto>.Ok(result, PaymentMessages.InvoiceAuditRecordedSuccess));
    }

    /// <summary>
    /// Queries the immutable audit trail of electronic receipts and VAT invoices for accounting compliance.
    /// </summary>
    /// <param name="paymentId">Optional filter by payment transaction GUID.</param>
    /// <param name="fromUtc">Optional lower time boundary.</param>
    /// <param name="toUtc">Optional upper time boundary.</param>
    /// <param name="page">Page number (default 1).</param>
    /// <param name="pageSize">Page size (default 20).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated audit log entries.</returns>
    [HttpGet("invoices/audit-logs")]
    [ProducesResponseType(typeof(ApiResponse<PagedInvoiceAuditLogsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInvoiceAuditLogs(
        [FromQuery] Guid? paymentId,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        EnsureAdmin();

        var query = new GetInvoiceAuditLogsQuery(paymentId, fromUtc, toUtc, page, pageSize);
        var result = await Sender.Send(query, cancellationToken);

        return Ok(ApiResponse<PagedInvoiceAuditLogsDto>.Ok(result, PaymentMessages.InvoiceAuditsRetrievedSuccess));
    }
}
