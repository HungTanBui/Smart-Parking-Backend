using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletQr;

/// <summary>
/// Query lấy mã Static QR riêng của ví người dùng hiện tại để nhận tiền nội bộ SPACEIN.
/// </summary>
public record GetWalletQrQuery(Guid UserId) : IRequest<WalletQrDto>;

