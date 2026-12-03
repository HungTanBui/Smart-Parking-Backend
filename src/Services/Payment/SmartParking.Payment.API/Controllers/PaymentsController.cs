using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Payment.API.Controllers.Base;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.API.Extensions;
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
using SmartParking.Payment.Application.Features.Payments.Commands.MarkCashRefundPaidOut;
using SmartParking.Payment.Application.Features.Payments.Commands.RecordCashPayment;
using SmartParking.Payment.Application.Features.Payments.Queries.GetDebtPaymentBySession;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentHistory;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPendingCashRefunds;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.API.Controllers;

/// <summary>
/// Controller for managing parking payment transactions, VNPAY, PayOS gateway interactions, and debt settlement.
/// Inherits ApiControllerBase for unified JWT claims extraction and MediatR dispatching.
/// Every endpoint requires a signed-in user except the gateway callbacks (VNPAY IPN/return, PayOS webhook).
/// </summary>
[ApiController]
[Route("api/v1/payments")]
[Authorize]
public class PaymentsController : ApiControllerBase
{
    private readonly ILogger<PaymentsController> _logger;

    /// <summary>
    /// Initializes a new instance of PaymentsController with MediatR and Logger.
    /// </summary>
    /// <param name="sender">MediatR sender instance.</param>
    /// <param name="logger">Logger instance.</param>
    public PaymentsController(ISender sender, ILogger<PaymentsController> logger) : base(sender)
    {
        _logger = logger;
    }

    /// <summary>
    /// Generates a VNPAY redirect URL with HMAC-SHA512 checksum for customer payment.
    /// </summary>
    /// <param name="request">Payment initialization parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment URL and transaction reference.</returns>
    [HttpPost("create-vnpay-url")]
    [ProducesResponseType(typeof(ApiResponse<CreatePaymentUrlResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateVnpayPaymentUrl(
        [FromBody] CreateVnpayPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var clientIp = HttpContext.GetClientIpAddress();
        var userId = GetUserId();

        var command = new CreateVnpayPaymentUrlCommand(
            Amount: request.Amount,
            OrderInfo: request.OrderInfo,
            PaymentType: request.PaymentType,
            OrderReferenceId: request.OrderReferenceId,
            UserId: userId,
            IpAddress: clientIp,
            ReturnUrl: request.ReturnUrl);

        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<CreatePaymentUrlResponseDto>.Ok(result, PaymentMessages.PaymentUrlCreatedSuccess));
    }

    /// <summary>
    /// Receives asynchronous Instant Payment Notification (IPN) from VNPAY server.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Standard VNPAY acknowledgment JSON.</returns>
    [HttpGet("vnpay-ipn")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(VnpayIpnResponseDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ProcessVnpayIpn(CancellationToken cancellationToken)
    {
        var queryParams = Request.Query.ToDictionary(k => k.Key, v => v.Value.ToString());
        var command = new ProcessVnpayIpnCommand(queryParams);
        var result = await Sender.Send(command, cancellationToken);

        _logger.LogInformation("VNPAY IPN processed with response: {RspCode} - {Message}", result.RspCode, result.Message);
        return Ok(result);
    }

    /// <summary>
    /// Handles user browser redirection back from VNPAY gateway after payment attempt.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment outcome transaction DTO.</returns>
    [HttpGet("vnpay-return")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<PaymentTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ProcessVnpayReturn(CancellationToken cancellationToken)
    {
        var queryParams = Request.Query.ToDictionary(k => k.Key, v => v.Value.ToString());
        var command = new ProcessVnpayReturnCommand(queryParams);
        var result = await Sender.Send(command, cancellationToken);

        if (result == null)
        {
            throw new BadRequestException(PaymentMessages.VnpaySignatureInvalid, ErrorCodes.VnpaySignatureInvalid);
        }

        var message = result.Status == PaymentStatus.Success || result.Status == PaymentStatus.Completed
            ? PaymentMessages.PaymentProcessedSuccess
            : $"Giao dịch không thành công: {result.FailureReason ?? "Lỗi từ cổng thanh toán"}";

        return Ok(ApiResponse<PaymentTransactionDto>.Ok(result, message));
    }

    /// <summary>
    /// Generates a PayOS checkout link and VietQR code for open banking payment.
    /// </summary>
    /// <param name="request">PayOS initialization parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>PayOS payment link details and QR code.</returns>
    [HttpPost("create-payos-url")]
    [ProducesResponseType(typeof(ApiResponse<CreatePayosPaymentUrlResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreatePayosPaymentUrl(
        [FromBody] CreatePayosPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();

        var command = new CreatePayosPaymentUrlCommand(
            Amount: request.Amount,
            OrderInfo: request.OrderInfo,
            PaymentType: request.PaymentType,
            OrderReferenceId: request.OrderReferenceId,
            UserId: userId,
            ReturnUrl: request.ReturnUrl,
            CancelUrl: request.CancelUrl,
            BuyerName: request.BuyerName,
            BuyerEmail: request.BuyerEmail,
            BuyerPhone: request.BuyerPhone);

        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<CreatePayosPaymentUrlResponseDto>.Ok(result, PaymentMessages.PayosUrlCreatedSuccess));
    }

    /// <summary>
    /// Receives asynchronous Server-to-Server Webhook notifications from PayOS gateway.
    /// </summary>
    /// <param name="payload">Payload containing transaction details and cryptographic signature.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Standard PayOS acknowledgment JSON.</returns>
    [HttpPost("payos-webhook")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PayosWebhookResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ProcessPayosWebhook(
        [FromBody] PayosWebhookPayload payload,
        CancellationToken cancellationToken)
    {
        var command = new ProcessPayosWebhookCommand(payload);
        var result = await Sender.Send(command, cancellationToken);

        _logger.LogInformation("PayOS webhook processed: {Message}", result.Message);
        return Ok(result);
    }

    /// <summary>
    /// Initiates a debt settlement payment link/QR code for an unpaid parking session.
    /// </summary>
    /// <param name="request">Debt payment parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment URL and QR code details.</returns>
    [HttpPost("pay-debt")]
    [ProducesResponseType(typeof(ApiResponse<CreateDebtPaymentUrlResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDebtPaymentUrl(
        [FromBody] CreateDebtPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var clientIp = HttpContext.GetClientIpAddress();
        var userId = GetUserId();

        var command = new CreateDebtPaymentUrlCommand(
            SessionId: request.SessionId,
            LicensePlate: request.LicensePlate,
            Amount: request.Amount,
            PaymentMethod: request.PaymentMethod,
            OrderInfo: request.OrderInfo,
            ReturnUrl: request.ReturnUrl,
            CancelUrl: request.CancelUrl,
            UserId: userId,
            IpAddress: clientIp);

        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<CreateDebtPaymentUrlResponseDto>.Ok(result, PaymentMessages.DebtPaymentUrlCreatedSuccess));
    }

    /// <summary>
    /// Records cash taken at a lot for a booking deposit or a session fee; allowed once per order.
    /// </summary>
    /// <param name="request">Cash payment details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recorded payment.</returns>
    [HttpPost("cash")]
    [Authorize(Roles = "Staff,Manager,Admin")]
    [ProducesResponseType(typeof(ApiResponse<RecordCashPaymentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RecordCashPayment(
        [FromBody] RecordCashPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var command = new RecordCashPaymentCommand(
            OrderReferenceId: request.OrderReferenceId,
            PaymentType: request.PaymentType,
            Amount: request.Amount,
            LotId: request.LotId,
            StaffUserId: GetUserId() ?? Guid.Empty,
            IsAdmin: IsAdmin(),
            IsManager: IsManager(),
            IsStaff: IsStaff(),
            Note: request.Note);

        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<RecordCashPaymentResponseDto>.Ok(result, PaymentMessages.CashPaymentRecordedSuccess));
    }

    /// <summary>
    /// Lists the cash refunds still to be handed back at a lot.
    /// </summary>
    /// <param name="lotId">Parking lot to list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Pending cash refunds, oldest first.</returns>
    [HttpGet("cash-refunds")]
    [Authorize(Roles = "Staff,Manager,Admin")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<CashRefundDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPendingCashRefunds([FromQuery] Guid lotId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new GetPendingCashRefundsQuery(lotId, GetUserId() ?? Guid.Empty, IsAdmin(), IsManager(), IsStaff()),
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<CashRefundDto>>.Ok(result, PaymentMessages.CashRefundsRetrievedSuccess));
    }

    /// <summary>
    /// Marks a cash refund as handed back at the counter; a second call returns 409 CASH_REFUND_ALREADY_PAID.
    /// </summary>
    /// <param name="id">Cash refund id.</param>
    /// <param name="request">Optional note.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed refund.</returns>
    [HttpPost("cash-refunds/{id:guid}/paid-out")]
    [Authorize(Roles = "Staff,Manager,Admin")]
    [ProducesResponseType(typeof(ApiResponse<MarkCashRefundPaidOutResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> MarkCashRefundPaidOut(
        Guid id,
        [FromBody] MarkCashRefundPaidOutRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new MarkCashRefundPaidOutCommand(id, GetUserId() ?? Guid.Empty, IsAdmin(), IsManager(), IsStaff(), request?.Note),
            cancellationToken);
        return Ok(ApiResponse<MarkCashRefundPaidOutResult>.Ok(result, PaymentMessages.CashRefundPaidOutSuccess));
    }

    /// <summary>
    /// Retrieves the latest debt settlement payment transaction for a parking session.
    /// </summary>
    /// <param name="sessionId">The parking session ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment transaction outcome DTO.</returns>
    [HttpGet("debt/session/{sessionId}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDebtPaymentBySession(
        string sessionId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetDebtPaymentBySessionQuery(sessionId, GetUserId(), IsAdmin()), cancellationToken);
        if (result == null)
        {
            throw new NotFoundException(PaymentMessages.DebtPaymentNotFound, ErrorCodes.DebtPaymentNotFound);
        }

        return Ok(ApiResponse<PaymentTransactionDto>.Ok(result, PaymentMessages.DebtPaymentRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves payment transaction status by PayOS OrderCode, synchronizing with PayOS in real time if Pending.
    /// </summary>
    /// <param name="orderCode">64-bit integer order code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment transaction outcome DTO.</returns>
    [HttpGet("payos/status/{orderCode:long}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPayosPaymentStatus(
        long orderCode,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPayosPaymentByOrderCodeQuery(orderCode, GetUserId(), IsAdmin()), cancellationToken);
        if (result == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.CODE_PAYMENT_NOT_FOUND);
        }

        return Ok(ApiResponse<PaymentTransactionDto>.Ok(result, PaymentMessages.PaymentRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves payment transaction details by transaction GUID.
    /// </summary>
    /// <param name="paymentId">Transaction primary key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment transaction details.</returns>
    [HttpGet("{paymentId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPaymentById(Guid paymentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPaymentByIdQuery(paymentId, GetUserId(), IsAdmin(), IsStaff(), IsManager()), cancellationToken);
        if (result == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.CODE_PAYMENT_NOT_FOUND);
        }

        return Ok(ApiResponse<PaymentTransactionDto>.Ok(result, PaymentMessages.PaymentRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves payment transaction details by gateway reference or business order ID.
    /// </summary>
    /// <param name="reference">Transaction reference or Order/Session reference.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment transaction details.</returns>
    [HttpGet("by-reference/{reference}")]
    [HttpGet("reference/{reference}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPaymentByReference(string reference, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPaymentByReferenceQuery(reference, GetUserId(), IsAdmin()), cancellationToken);
        if (result == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.CODE_PAYMENT_NOT_FOUND);
        }

        return Ok(ApiResponse<PaymentTransactionDto>.Ok(result, PaymentMessages.PaymentRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves paginated payment history for the authenticated user.
    /// </summary>
    /// <param name="status">Optional status filter.</param>
    /// <param name="page">Page index.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="pageNumber">Optional alias for page index to match frontend naming.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated user payments list.</returns>
    [HttpGet("history")]
    [ProducesResponseType(typeof(ApiResponse<PagedPaymentHistoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetPaymentHistory(
        [FromQuery] PaymentStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default,
        [FromQuery] int? pageNumber = null)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var actualPage = pageNumber.HasValue && pageNumber.Value > 0 ? pageNumber.Value : page;
        var result = await Sender.Send(new GetPaymentHistoryQuery(userId.Value, status, actualPage, pageSize), cancellationToken);
        return Ok(ApiResponse<PagedPaymentHistoryDto>.Ok(result, PaymentMessages.PaymentHistoryRetrievedSuccess));
    }
}
