using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;

/// <summary>
/// Xử lý tra cứu thông tin người thụ hưởng qua Số điện thoại hoặc mã QR ví trước khi chuyển tiền.
/// </summary>
public class LookupWalletRecipientHandler : IRequestHandler<LookupWalletRecipientQuery, WalletRecipientDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IWalletQrService _walletQrService;
    private readonly IUserContactGateway _userContactGateway;
    private readonly ILogger<LookupWalletRecipientHandler> _logger;

    public LookupWalletRecipientHandler(
        IWalletRepository walletRepository,
        IWalletQrService walletQrService,
        IUserContactGateway userContactGateway,
        ILogger<LookupWalletRecipientHandler> logger)
    {
        _walletRepository = walletRepository;
        _walletQrService = walletQrService;
        _userContactGateway = userContactGateway;
        _logger = logger;
    }

    /// <summary>
    /// Resolves and validates a wallet transfer recipient. A phone lookup shows the full name
    /// of a recipient who can receive transfers so the sender can verify the destination.
    /// </summary>
    /// <param name="request">The caller and recipient lookup criteria.</param>
    /// <param name="cancellationToken">Cancellation token for the lookup.</param>
    /// <returns>The recipient's display name, masked phone number, and wallet status.</returns>
    public async Task<WalletRecipientDto> Handle(LookupWalletRecipientQuery request, CancellationToken cancellationToken)
    {
        Guid targetUserId;
        string? resolvedPhone = null;
        string? resolvedFullName = null;
        var isPhoneLookup = string.IsNullOrWhiteSpace(request.QrData) && !string.IsNullOrWhiteSpace(request.Phone);

        // 1. Phân giải từ dữ liệu mã QR nếu có
        if (!string.IsNullOrWhiteSpace(request.QrData))
        {
            var decoded = _walletQrService.DecodeStaticQr(request.QrData);
            if (!decoded.IsValid)
            {
                throw new BadRequestException(decoded.Error ?? PaymentMessages.InvalidQrCode, ErrorCodes.CODE_INVALID_QR_CODE);
            }

            if (decoded.UserId.HasValue)
            {
                targetUserId = decoded.UserId.Value;
            }
            else if (decoded.WalletId.HasValue)
            {
                var targetWallet = await _walletRepository.GetByIdAsync(decoded.WalletId.Value, cancellationToken);
                if (targetWallet == null)
                {
                    throw new NotFoundException(PaymentMessages.RecipientNotFound, ErrorCodes.CODE_RECIPIENT_NOT_FOUND);
                }
                targetUserId = targetWallet.UserId;
            }
            else
            {
                throw new BadRequestException(PaymentMessages.InvalidQrCode, ErrorCodes.CODE_INVALID_QR_CODE);
            }
        }
        // 2. Tra cứu từ Số điện thoại
        else if (isPhoneLookup)
        {
            var contact = await _userContactGateway.GetUserByPhoneAsync(request.Phone!.Trim(), cancellationToken);
            if (contact == null)
            {
                throw new NotFoundException(PaymentMessages.RecipientNotFound, ErrorCodes.CODE_RECIPIENT_NOT_FOUND);
            }

            targetUserId = contact.UserId;
            resolvedPhone = contact.PhoneNumber;
            resolvedFullName = contact.FullName;
        }
        // 3. Tra cứu từ UserId trực tiếp
        else if (request.ReceiverUserId.HasValue && request.ReceiverUserId.Value != Guid.Empty)
        {
            targetUserId = request.ReceiverUserId.Value;
        }
        else
        {
            throw new BadRequestException(PaymentMessages.ReceiverPhoneOrIdRequired);
        }

        // 4. Ngăn chặn tự tra cứu chuyển tiền cho chính mình
        if (request.CurrentUserId == targetUserId)
        {
            throw new BadRequestException(PaymentMessages.CannotTransferToSelf, ErrorCodes.CODE_CANNOT_TRANSFER_TO_SELF);
        }

        // 5. Lấy thông tin họ tên & số điện thoại nếu chưa có
        if (string.IsNullOrWhiteSpace(resolvedFullName) || string.IsNullOrWhiteSpace(resolvedPhone))
        {
            var contact = await _userContactGateway.GetUserContactAsync(targetUserId, cancellationToken);
            if (contact != null)
            {
                resolvedFullName = contact.FullName;
                resolvedPhone = contact.PhoneNumber;
            }
        }

        // 6. Kiểm tra trạng thái ví người nhận
        var wallet = await _walletRepository.GetByUserIdAsync(targetUserId, cancellationToken);
        var isWalletActive = wallet == null || wallet.Status == WalletStatus.Active;

        var finalFullName = "Hội viên SPACEIN";
        if (!string.IsNullOrWhiteSpace(resolvedFullName))
        {
            finalFullName = isPhoneLookup && isWalletActive
                ? resolvedFullName.Trim()
                : MaskFullName(resolvedFullName);
        }
        var maskedPhone = MaskPhoneNumber(resolvedPhone ?? string.Empty);

        _logger.LogInformation("Đã xác định người nhận tiền: UserId={UserId}", targetUserId);

        return new WalletRecipientDto(
            UserId: targetUserId,
            FullName: finalFullName,
            MaskedPhone: maskedPhone,
            IsWalletActive: isWalletActive);
    }

    /// <summary>
    /// Masks a full name so the sender can recognise the recipient without learning the whole name,
    /// e.g. "Nguyễn Văn An" becomes "Nguyễn V*** A".
    /// </summary>
    /// <param name="fullName">The recipient's full name.</param>
    /// <returns>The masked name.</returns>
    public static string MaskFullName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return string.Empty;
        }

        if (parts.Length == 1)
        {
            return MaskWord(parts[0]);
        }

        // Keep the family name readable; it is shared by many people and helps confirm the recipient.
        var middle = parts.Skip(1).Take(parts.Length - 2).Select(MaskWord);
        var last = parts[^1][..1];
        return string.Join(" ", new[] { parts[0] }.Concat(middle).Append(last));
    }

    private static string MaskWord(string word)
    {
        return word.Length <= 1 ? word : word[0] + "***";
    }

    private static string MaskPhoneNumber(string phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        if (phone.Length < 7)
        {
            return new string('*', phone.Length);
        }

        // Ví dụ: 0912345678 -> 091****678
        var prefix = phone[..3];
        var suffix = phone[^3..];
        var mask = new string('*', Math.Max(0, phone.Length - 6));
        return $"{prefix}{mask}{suffix}";
    }
}

