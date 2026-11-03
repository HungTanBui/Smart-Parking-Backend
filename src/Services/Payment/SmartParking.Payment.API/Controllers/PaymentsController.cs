using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Payment.API.Controllers.Base;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentHistory;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.API.Controllers;

/// <summary>
/// Controller for managing parking payment transactions and VNPAY gateway interactions.
/// Inherits ApiControllerBase for unified JWT claims extraction and MediatR dispatching.
/// </summary>
[ApiController]
[Route("api/v1/payments")]
public class PaymentsController : ApiControllerBase
{
    private readonly ILogger<PaymentsController> _logger;

    /// <summary>
    /// Initializes a new instance of PaymentsController.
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
        var clientIp = GetClientIpAddress();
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

        var message = result.Status == PaymentStatus.Completed
            ? PaymentMessages.PaymentProcessedSuccess
            : $"Giao dịch không thành công: {result.FailureReason ?? "Lỗi từ cổng thanh toán"}";

        return Ok(ApiResponse<PaymentTransactionDto>.Ok(result, message));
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
        var result = await Sender.Send(new GetPaymentByIdQuery(paymentId), cancellationToken);
        if (result == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound);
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
    [ProducesResponseType(typeof(ApiResponse<PaymentTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPaymentByReference(string reference, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPaymentByReferenceQuery(reference), cancellationToken);
        if (result == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound);
        }

        return Ok(ApiResponse<PaymentTransactionDto>.Ok(result, PaymentMessages.PaymentRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves paginated payment history for the authenticated user.
    /// </summary>
    /// <param name="status">Optional status filter.</param>
    /// <param name="page">Page index.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated user payments list.</returns>
    [HttpGet("history")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<PagedPaymentHistoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetPaymentHistory(
        [FromQuery] PaymentStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess);
        }

        var result = await Sender.Send(new GetPaymentHistoryQuery(userId.Value, status, page, pageSize), cancellationToken);
        return Ok(ApiResponse<PagedPaymentHistoryDto>.Ok(result, PaymentMessages.PaymentHistoryRetrievedSuccess));
    }

    private string GetClientIpAddress()
    {
        if (Request.Headers.TryGetValue("X-Forwarded-For", out var forwardedFor) && !string.IsNullOrWhiteSpace(forwardedFor))
        {
            return forwardedFor.ToString().Split(',')[0].Trim();
        }

        return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
    }
}
