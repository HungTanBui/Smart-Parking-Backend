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
using SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyPoints;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyHistory;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltySummary;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletByUserId;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletQr;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletTransactions;
using SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.API.Controllers;

/// <summary>
/// Controller quản lý ví thanh toán người dùng, hỗ trợ nạp tiền, rút tiền và thanh toán trực tiếp cho đặt chỗ (Booking).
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
    /// Lấy thông tin số dư và trạng thái ví của người dùng hiện tại (tự động tạo ví mới nếu chưa có).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thông tin chi tiết ví và số dư khả dụng.</returns>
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
    /// Lấy danh sách lịch sử biến động số dư / giao dịch ví có phân trang và lọc theo loại giao dịch.
    /// </summary>
    /// <param name="page">Số trang (mặc định 1).</param>
    /// <param name="pageSize">Số bản ghi mỗi trang (mặc định 20).</param>
    /// <param name="type">Loại giao dịch (Topup, Withdraw, Payment, Refund).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Danh sách giao dịch ví phân trang.</returns>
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
    /// Nạp tiền vào ví người dùng (hỗ trợ nạp trực tiếp Direct hoặc tạo URL thanh toán qua cổng VNPAY / PayOS).
    /// </summary>
    /// <param name="request">Thông tin yêu cầu nạp tiền.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Kết quả nạp trực tiếp hoặc liên kết thanh toán cổng tương ứng.</returns>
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
    /// Thiết lập mã PIN bảo mật cho ví lần đầu.
    /// </summary>
    /// <param name="request">Mã PIN mới 6 số và xác nhận mã PIN.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Kết quả thiết lập mã PIN ví.</returns>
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
    /// Thay đổi mã PIN bảo mật của ví.
    /// </summary>
    /// <param name="request">Mã PIN cũ, mã PIN mới 6 số và xác nhận mã PIN mới.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Kết quả thay đổi mã PIN ví.</returns>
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
    /// Yêu cầu gửi mã OTP để đặt lại mã PIN ví qua Email hoặc SMS khi quên mã PIN.
    /// </summary>
    /// <param name="request">Kênh nhận OTP ("Email" hoặc "Sms"); OTP luôn gửi tới email/SĐT của tài khoản.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thông tin kênh gửi và thời gian hiệu lực của mã OTP.</returns>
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
    /// Xác thực mã OTP và đặt lại mã PIN ví mới (tự động mở khóa ví nếu đang bị khóa do nhập sai PIN).
    /// </summary>
    /// <param name="request">Mã OTP, mã PIN mới 6 số và xác nhận mã PIN mới.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Kết quả đặt lại mã PIN ví thành công.</returns>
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
    /// Yêu cầu rút tiền từ ví về tài khoản ngân hàng thụ hưởng (yêu cầu nhập mã PIN ví).
    /// </summary>
    /// <param name="request">Thông tin rút tiền, tài khoản ngân hàng thụ hưởng và mã PIN.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Kết quả giao dịch rút tiền và số dư còn lại.</returns>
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
    /// Chuyển tiền từ ví người dùng hiện tại sang ví người dùng khác trong hệ thống (yêu cầu mã PIN ví).
    /// </summary>
    /// <param name="request">Thông tin người nhận, số tiền, mã PIN và lời nhắn.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Kết quả giao dịch chuyển tiền và số dư còn lại.</returns>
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
    /// Lấy mã Static QR định danh ví riêng của người dùng hiện tại để nhận tiền chuyển nội bộ SPACEIN.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thông tin mã QR, chuỗi payload ký số và URL hình ảnh mã QR.</returns>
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
    /// Tra cứu thông tin người nhận tiền theo số điện thoại trước khi thực hiện chuyển tiền.
    /// </summary>
    /// <param name="phone">Số điện thoại người nhận.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thông tin người thụ hưởng (tên, số điện thoại đã che, trạng thái ví).</returns>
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
    /// Giải mã và tra cứu thông tin người nhận từ chuỗi dữ liệu mã QR quét được.
    /// </summary>
    /// <param name="request">Dữ liệu mã QR quét được từ camera.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thông tin người thụ hưởng (tên, số điện thoại đã che, trạng thái ví).</returns>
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
    /// Thanh toán phí đặt trước chỗ đỗ xe (Booking/Reservation) trực tiếp từ số dư ví.
    /// </summary>
    /// <param name="request">Thông tin mã đặt chỗ cần thanh toán.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Kết quả giao dịch thanh toán thành công và xác nhận đặt chỗ.</returns>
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
    /// Cập nhật cài đặt hạn mức ví (ngưỡng cảnh báo số dư thấp, hạn mức không cần PIN, hạn mức chi tiêu 1 ngày).
    /// </summary>
    /// <param name="request">Thông tin các hạn mức mới.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thông tin ví sau khi cập nhật hạn mức.</returns>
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
    /// Chuyển đổi trạng thái tạm khóa hoặc mở khóa ví.
    /// </summary>
    /// <param name="request">Tuỳ chọn trạng thái khóa cụ thể, lý do và mã PIN (bắt buộc khi mở khóa ví đã có PIN).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Thông tin ví sau khi thay đổi trạng thái khóa.</returns>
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
}

/// <summary>
/// Request payload for redeeming loyalty points into wallet balance.
/// </summary>
/// <param name="Points">Number of points to redeem (minimum 100, multiple of 100).</param>
public sealed record RedeemLoyaltyPointsRequest(int Points);
