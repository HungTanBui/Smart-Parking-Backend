using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Payment.API.Controllers.Base;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CancelReceipt;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptByPaymentId;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.API.Controllers;

/// <summary>
/// Controller for managing, issuing, cancelling, and rendering printable 80mm/screen payment receipts.
/// </summary>
[ApiController]
[Route("api/v1/payments")]
[Authorize]
public class ReceiptsController : ApiControllerBase
{
    public ReceiptsController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Explicitly issues a payment receipt for a completed payment transaction.
    /// Idempotent: repeated calls for the same payment return the existing receipt.
    /// </summary>
    /// <param name="paymentId">Payment transaction GUID.</param>
    /// <param name="request">Optional customer details and notes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Issued or existing receipt DTO.</returns>
    [HttpPost("{paymentId:guid}/receipt")]
    [ProducesResponseType(typeof(ApiResponse<PaymentReceiptDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateReceipt(
        Guid paymentId,
        [FromBody] CreateReceiptRequest? request,
        CancellationToken cancellationToken)
    {
        await EnsureCanViewPaymentAsync(paymentId, cancellationToken);

        var actorId = GetUserId();
        var actorEmail = GetUserEmail() ?? User.Identity?.Name;
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();

        var command = new CreateReceiptCommand(
            PaymentId: paymentId,
            PayerName: request?.PayerName,
            LicensePlate: request?.LicensePlate,
            ParkingLotName: request?.ParkingLotName,
            Notes: request?.Notes,
            ActorId: actorId,
            ActorEmail: actorEmail,
            IpAddress: ipAddress,
            UserAgent: userAgent);

        var result = await Sender.Send(command, cancellationToken);

        return Ok(ApiResponse<PaymentReceiptDto>.Ok(result, PaymentMessages.ReceiptCreatedSuccess));
    }

    /// <summary>
    /// Cancels/voids an issued payment receipt with an explicit justification reason.
    /// </summary>
    /// <param name="paymentId">Payment transaction GUID.</param>
    /// <param name="request">Cancellation reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated receipt DTO with Cancelled status.</returns>
    [HttpPost("{paymentId:guid}/receipt/cancel")]
    [ProducesResponseType(typeof(ApiResponse<PaymentReceiptDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CancelReceipt(
        Guid paymentId,
        [FromBody] CancelReceiptRequest request,
        CancellationToken cancellationToken)
    {
        EnsureAdmin();

        var actorId = GetUserId();
        var actorEmail = GetUserEmail() ?? User.Identity?.Name;
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();

        var command = new CancelReceiptCommand(
            PaymentId: paymentId,
            CancellationReason: request.CancellationReason,
            ActorId: actorId,
            ActorEmail: actorEmail,
            IpAddress: ipAddress,
            UserAgent: userAgent);

        var result = await Sender.Send(command, cancellationToken);

        return Ok(ApiResponse<PaymentReceiptDto>.Ok(result, PaymentMessages.ReceiptCancelledSuccess));
    }

    /// <summary>
    /// Retrieves payment receipt structured JSON metadata by payment transaction ID (Pure Read-Only).
    /// </summary>
    /// <param name="paymentId">Payment transaction GUID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Receipt structured DTO.</returns>
    [HttpGet("{paymentId:guid}/receipt")]
    [ProducesResponseType(typeof(ApiResponse<PaymentReceiptDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReceipt(Guid paymentId, CancellationToken cancellationToken)
    {
        await EnsureCanViewPaymentAsync(paymentId, cancellationToken);

        var query = new GetReceiptByPaymentIdQuery(paymentId);
        var result = await Sender.Send(query, cancellationToken);

        return Ok(ApiResponse<PaymentReceiptDto>.Ok(result, PaymentMessages.ReceiptRetrievedSuccess));
    }

    /// <summary>
    /// Renders and returns a self-contained, printable HTML document for 80mm thermal receipt printers.
    /// </summary>
    /// <param name="paymentId">Payment transaction GUID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Semantic HTML receipt document.</returns>
    [HttpGet("{paymentId:guid}/receipt/html")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReceiptHtml(Guid paymentId, CancellationToken cancellationToken)
    {
        await EnsureCanViewPaymentAsync(paymentId, cancellationToken);

        var actorId = GetUserId();
        var actorEmail = GetUserEmail() ?? User.Identity?.Name;
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();

        var query = new GetReceiptHtmlByPaymentIdQuery(paymentId, actorId, actorEmail, ipAddress, userAgent);
        var html = await Sender.Send(query, cancellationToken);

        return Content(html, "text/html; charset=utf-8");
    }
}
