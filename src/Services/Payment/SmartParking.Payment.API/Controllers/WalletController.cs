using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartParking.Payment.API.RateLimiting;
using SmartParking.Payment.API.Controllers.Base;
using SmartParking.Payment.API.Extensions;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Wallet.Commands.ChangeWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.SetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;
using SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.UpdateWalletSettings;
using SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.MarkLoyaltyVoucherUsed;
using SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyPoints;
using SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyVoucher;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyHistory;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltySummary;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyVouchers;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletByUserId;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletQr;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletTransactions;
using SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.API.Controllers;

/// <summary>
/// Controller managing user payment wallets, supporting top-ups, withdrawals, and direct payments for bookings.
/// </summary>
[ApiController]
[Route("api/v1/wallet")]
[Authorize]
public class WalletController : ApiControllerBase
{
    /// <summary>
    /// Creates the wallet controller.
    /// </summary>
    /// <param name="sender">MediatR sender for the wallet commands and queries.</param>
    public WalletController(ISender sender) : base(sender)
    {
    }

    /// <summary>
    /// Retrieves the balance and status of the current user's wallet (automatically creating a new wallet if one does not exist).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Detailed wallet information and available balance.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<WalletDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetWallet(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(new GetWalletByUserIdQuery(userId.Value), cancellationToken);
        return Ok(ApiResponse<WalletDto>.Ok(result, PaymentMessages.WalletRetrievedSuccess));
    }

    /// <summary>
    /// Retrieves a paginated list of wallet balance/transaction history, optionally filtered by transaction type.
    /// </summary>
    /// <param name="page">Page number (default 1).</param>
    /// <param name="pageSize">Number of records per page (default 20).</param>
    /// <param name="type">Transaction type (Topup, Withdraw, Payment, Refund).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated list of wallet transactions.</returns>
    [HttpGet("transactions")]
    [ProducesResponseType(typeof(ApiResponse<PagedWalletTransactionsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] WalletTransactionType? type = null,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var query = new GetWalletTransactionsQuery(userId.Value, page, pageSize, type);
        var result = await Sender.Send(query, cancellationToken);
        return Ok(ApiResponse<PagedWalletTransactionsDto>.Ok(result, PaymentMessages.WalletTransactionsRetrievedSuccess));
    }

    /// <summary>
    /// Tops up the user's wallet (supports direct top-up or generating a payment URL via VNPAY / PayOS).
    /// </summary>
    /// <param name="request">Wallet top-up request details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The direct top-up result or the corresponding payment gateway URL.</returns>
    [HttpPost("topup")]
    [ProducesResponseType(typeof(ApiResponse<TopupWalletResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> TopupWallet(
        [FromBody] TopupWalletRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var clientIp = HttpContext.GetClientIpAddress();
        var command = new TopupWalletCommand(
            UserId: userId.Value,
            Amount: request.Amount,
            PaymentMethod: request.PaymentMethod,
            Description: request.Description,
            ReturnUrl: request.ReturnUrl,
            CancelUrl: request.CancelUrl,
            IpAddress: clientIp,
            IsAdmin: IsAdmin());

        var result = await Sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TopupWalletResponseDto>.Ok(result, PaymentMessages.WalletTopupSuccess));
    }

    /// <summary>
    /// Sets the wallet security PIN for the first time.
    /// </summary>
    /// <param name="request">New 6-digit PIN and PIN confirmation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result of setting the wallet PIN.</returns>
    [HttpPost("pin")]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> SetWalletPin(
        [FromBody] SetWalletPinRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var command = new SetWalletPinCommand(
            UserId: userId.Value,
            Pin: request.Pin,
            ConfirmPin: request.ConfirmPin);

        await Sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<object?>.Ok(null, PaymentMessages.WalletPinSetSuccess));
    }

    /// <summary>
    /// Changes the wallet security PIN.
    /// </summary>
    /// <param name="request">Old PIN, new 6-digit PIN, and new PIN confirmation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result of changing the wallet PIN.</returns>
    [HttpPut("pin")]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ChangeWalletPin(
        [FromBody] ChangeWalletPinRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var command = new ChangeWalletPinCommand(
            UserId: userId.Value,
            OldPin: request.OldPin,
            NewPin: request.NewPin,
            ConfirmNewPin: request.ConfirmNewPin);

        await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<object?>.Ok(null, PaymentMessages.WalletPinChangedSuccess));
    }

    /// <summary>
    /// Requests an OTP to reset the wallet PIN via Email or SMS when the PIN is forgotten.
    /// </summary>
    /// <param name="request">OTP delivery channel ("Email" or "Sms"); the OTP is always sent to the account's email or phone number.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Delivery channel information and OTP validity duration.</returns>
    [HttpPost("pin/forgot")]
    [ProducesResponseType(typeof(ApiResponse<ForgotWalletPinResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ForgotWalletPin(
        [FromBody] ForgotWalletPinRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var email = User.FindFirst(ClaimTypes.Email)?.Value
                    ?? User.FindFirst("email")?.Value;
        var fullName = User.FindFirst("fullName")?.Value;

        var command = new ForgotWalletPinCommand(
            UserId: userId.Value,
            Channel: request.Channel,
            UserEmailFromToken: email,
            UserFullNameFromToken: fullName);

        var result = await Sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<ForgotWalletPinResponseDto>.Ok(result, PaymentMessages.WalletPinOtpSentSuccess));
    }

    /// <summary>
    /// Verifies the OTP and sets a new wallet PIN (automatically unlocks the wallet if it was locked due to incorrect PIN attempts).
    /// </summary>
    /// <param name="request">OTP code, new 6-digit PIN, and new PIN confirmation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result indicating the wallet PIN was reset successfully.</returns>
    [HttpPut("pin/reset")]
    [HttpPost("pin/reset")]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ResetWalletPin(
        [FromBody] ResetWalletPinRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var command = new ResetWalletPinCommand(
            UserId: userId.Value,
            Otp: request.Otp,
            NewPin: request.NewPin,
            ConfirmNewPin: request.ConfirmNewPin);

        await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<object?>.Ok(null, PaymentMessages.WalletPinResetSuccess));
    }

    /// <summary>
    /// Requests a withdrawal from the wallet to a beneficiary bank account (requires the wallet PIN).
    /// </summary>
    /// <param name="request">Withdrawal details, beneficiary bank account information, and wallet PIN.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Withdrawal transaction result and remaining balance.</returns>
    [HttpPost("withdraw")]
    [ProducesResponseType(typeof(ApiResponse<WithdrawWalletResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> WithdrawWallet(
        [FromBody] WithdrawWalletRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var command = new WithdrawWalletCommand(
            UserId: userId.Value,
            Amount: request.Amount,
            BankName: request.BankName,
            BankAccountNumber: request.BankAccountNumber,
            BankAccountHolder: request.BankAccountHolder,
            Pin: request.Pin,
            Note: request.Note);

        var result = await Sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<WithdrawWalletResponseDto>.Ok(result, PaymentMessages.WalletWithdrawSuccess));
    }

    /// <summary>
    /// Transfers funds from the current user's wallet to another user's wallet within the system (requires the wallet PIN).
    /// </summary>
    /// <param name="request">Recipient details, transfer amount, wallet PIN, and optional note.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transfer transaction result and remaining balance.</returns>
    [HttpPost("transfer")]
    [ProducesResponseType(typeof(ApiResponse<TransferWalletResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> TransferWallet(
        [FromBody] TransferWalletRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var command = new TransferWalletCommand(
            SenderUserId: userId.Value,
            ReceiverUserId: request.ReceiverUserId,
            Amount: request.Amount,
            Pin: request.Pin,
            Note: request.Note,
            ReceiverPhone: request.ReceiverPhone);

        var result = await Sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TransferWalletResponseDto>.Ok(result, PaymentMessages.WalletTransferSuccess));
    }

    /// <summary>
    /// Retrieves the current user's static QR code for receiving internal SPACEIN wallet transfers.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>QR code information, signed payload string, and QR code image URL.</returns>
    [HttpGet("qr")]
    [ProducesResponseType(typeof(ApiResponse<WalletQrDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetWalletQr(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(new GetWalletQrQuery(userId.Value), cancellationToken);
        return Ok(ApiResponse<WalletQrDto>.Ok(result, PaymentMessages.WalletQrFetchedSuccess));
    }

    /// <summary>
    /// Looks up recipient details by phone number before performing a wallet transfer.
    /// </summary>
    /// <param name="phone">Recipient's phone number.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Beneficiary details (name, masked phone number, and wallet status).</returns>
    [HttpGet("recipient")]
    [EnableRateLimiting(RecipientLookupRateLimit.PolicyName)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ApiResponse<WalletRecipientDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> LookupRecipientByPhone(
        [FromQuery] string phone,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(new LookupWalletRecipientQuery(userId.Value, Phone: phone), cancellationToken);
        return Ok(ApiResponse<WalletRecipientDto>.Ok(result, PaymentMessages.RecipientFoundSuccess));
    }

    /// <summary>
    /// Decodes and looks up recipient details from a scanned QR code payload string.
    /// </summary>
    /// <param name="request">QR code payload scanned from the camera.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Beneficiary details (name, masked phone number, and wallet status).</returns>
    [HttpPost("resolve-qr")]
    [EnableRateLimiting(RecipientLookupRateLimit.PolicyName)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ApiResponse<WalletRecipientDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ResolveRecipientQr(
        [FromBody] ResolveQrRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(new LookupWalletRecipientQuery(userId.Value, QrData: request.QrData), cancellationToken);
        return Ok(ApiResponse<WalletRecipientDto>.Ok(result, PaymentMessages.RecipientFoundSuccess));
    }

    /// <summary>
    /// Pays a parking reservation/booking fee directly from the wallet balance.
    /// </summary>
    /// <param name="request">Booking identifier and payment details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Successful payment transaction result and booking confirmation.</returns>
    [HttpPost("pay-booking")]
    [ProducesResponseType(typeof(ApiResponse<PayBookingWithWalletResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> PayBookingWithWallet(
        [FromBody] PayBookingWithWalletRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var command = new PayBookingWithWalletCommand(
            UserId: userId.Value,
            BookingId: request.BookingId,
            Pin: request.Pin,
            Note: request.Note);

        var result = await Sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<PayBookingWithWalletResponseDto>.Ok(result, PaymentMessages.WalletPayBookingSuccess));
    }

    /// <summary>
    /// Updates wallet limit settings (low-balance alert threshold, PIN-free payment limit, and daily spending limit).
    /// </summary>
    /// <param name="request">Updated wallet limit values.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated wallet information after applying the new limits.</returns>
    [HttpPut("settings")]
    [ProducesResponseType(typeof(ApiResponse<WalletDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> UpdateWalletSettings(
        [FromBody] UpdateWalletSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var command = new UpdateWalletSettingsCommand(
            UserId: userId.Value,
            LowBalanceAlertThreshold: request.LowBalanceAlertThreshold,
            PinFreePaymentLimit: request.PinFreePaymentLimit,
            DailySpendingLimit: request.DailySpendingLimit);

        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<WalletDto>.Ok(result, PaymentMessages.WalletSettingsUpdatedSuccess));
    }

    /// <summary>
    /// Toggles the temporary lock or unlock status of the wallet.
    /// </summary>
    /// <param name="request">Optional target lock state, reason, and PIN (required when unlocking a wallet that has a PIN set).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Wallet information after updating the lock status.</returns>
    [HttpPut("lock")]
    [HttpPost("toggle-lock")]
    [ProducesResponseType(typeof(ApiResponse<WalletDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ToggleWalletLock(
        [FromBody] ToggleWalletLockRequest? request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var command = new ToggleWalletLockCommand(
            UserId: userId.Value,
            Lock: request?.Lock,
            Reason: request?.Reason,
            Pin: request?.Pin);

        var result = await Sender.Send(command, cancellationToken);
        return Ok(ApiResponse<WalletDto>.Ok(result, PaymentMessages.WalletLockStatusUpdatedSuccess));
    }

    /// <summary>
    /// Retrieves the authenticated user's loyalty point balance, tier, and earn/redeem policy rates.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Loyalty summary details.</returns>
    [HttpGet("loyalty")]
    [ProducesResponseType(typeof(ApiResponse<LoyaltySummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetLoyaltySummary(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(new GetLoyaltySummaryQuery(userId.Value), cancellationToken);
        return Ok(ApiResponse<LoyaltySummaryDto>.Ok(result, "Lấy thông tin điểm thưởng Loyalty thành công."));
    }

    /// <summary>
    /// Retrieves paginated loyalty point transaction history for the authenticated user.
    /// </summary>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Page size (max 50).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated loyalty transactions.</returns>
    [HttpGet("loyalty/history")]
    [ProducesResponseType(typeof(ApiResponse<PagedLoyaltyTransactionsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetLoyaltyHistory(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(new GetLoyaltyHistoryQuery(userId.Value, page, pageSize), cancellationToken);
        return Ok(ApiResponse<PagedLoyaltyTransactionsDto>.Ok(result, "Lấy lịch sử điểm thưởng Loyalty thành công."));
    }

    /// <summary>
    /// Redeems loyalty points into the authenticated user's SPACEIN wallet balance (100 points = 10,000 VND).
    /// </summary>
    /// <param name="request">Redeem points payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Redemption result including added bonus VND and updated balances.</returns>
    [HttpPost("loyalty/redeem")]
    [ProducesResponseType(typeof(ApiResponse<RedeemLoyaltyPointsResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RedeemLoyaltyPoints(
        [FromBody] RedeemLoyaltyPointsRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(new RedeemLoyaltyPointsCommand(userId.Value, request.Points), cancellationToken);
        return Ok(ApiResponse<RedeemLoyaltyPointsResponseDto>.Ok(result, "Quy đổi điểm thưởng thành công."));
    }

    /// <summary>
    /// Retrieves all loyalty discount vouchers redeemed by the authenticated user.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of owned loyalty vouchers.</returns>
    [HttpGet("loyalty/vouchers")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LoyaltyVoucherDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetLoyaltyVouchers(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(new GetLoyaltyVouchersQuery(userId.Value), cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<LoyaltyVoucherDto>>.Ok(result, "Lấy danh sách voucher điểm thưởng thành công."));
    }

    /// <summary>
    /// Redeems loyalty points into a discount parking voucher (5,000 / 10,000 / 20,000 VND).
    /// </summary>
    /// <param name="request">Selected voucher package payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Issued voucher details and updated loyalty point balances.</returns>
    [HttpPost("loyalty/redeem-voucher")]
    [ProducesResponseType(typeof(ApiResponse<RedeemLoyaltyVoucherResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RedeemLoyaltyVoucher(
        [FromBody] RedeemLoyaltyVoucherRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(
            new RedeemLoyaltyVoucherCommand(userId.Value, request.VoucherAmount, request.TierKey),
            cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<RedeemLoyaltyVoucherResponseDto>.Ok(result, "Đổi voucher giảm giá thành công."));
    }

    /// <summary>
    /// Marks a loyalty voucher owned by the authenticated user as used.
    /// </summary>
    /// <param name="code">Voucher code to consume.</param>
    /// <param name="request">Optional booking or payment reference payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated voucher DTO.</returns>
    [HttpPost("loyalty/vouchers/{code}/use")]
    [ProducesResponseType(typeof(ApiResponse<LoyaltyVoucherDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkLoyaltyVoucherUsed(
        [FromRoute] string code,
        [FromBody] UseLoyaltyVoucherRequest? request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (!userId.HasValue)
        {
            throw new UnauthorizedException(PaymentMessages.UnauthorizedAccess, ErrorCodes.CODE_UNAUTHORIZED);
        }

        var result = await Sender.Send(
            new MarkLoyaltyVoucherUsedCommand(userId.Value, code, request?.ReferenceId),
            cancellationToken);
        return Ok(ApiResponse<LoyaltyVoucherDto>.Ok(result, "Đã ghi nhận sử dụng voucher."));
    }
}

/// <summary>
/// Request payload for redeeming loyalty points into wallet balance.
/// </summary>
/// <param name="Points">Number of points to redeem (minimum 100, multiple of 100).</param>
public sealed record RedeemLoyaltyPointsRequest(int Points);

/// <summary>
/// Request payload for redeeming loyalty points into a discount parking voucher.
/// </summary>
/// <param name="VoucherAmount">Discount denomination in VND (5000, 10000, or 20000).</param>
/// <param name="TierKey">Optional canonical package key (e.g., <c>VOUCHER_10K</c>).</param>
public sealed record RedeemLoyaltyVoucherRequest(decimal? VoucherAmount = null, string? TierKey = null);

/// <summary>
/// Request payload for marking a loyalty voucher as used after checkout.
/// </summary>
/// <param name="ReferenceId">Optional booking or payment reference identifier.</param>
public sealed record UseLoyaltyVoucherRequest(string? ReferenceId = null);
