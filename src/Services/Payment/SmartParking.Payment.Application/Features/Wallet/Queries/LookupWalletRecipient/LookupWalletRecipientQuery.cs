using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;

/// <summary>
/// Query tra cứu thông tin người thụ hưởng qua Số điện thoại, mã Static QR hoặc UserId.
/// </summary>
public record LookupWalletRecipientQuery(
    Guid CurrentUserId,
    string? Phone = null,
    string? QrData = null,
    Guid? ReceiverUserId = null) : IRequest<WalletRecipientDto>;

