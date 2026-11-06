using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletQr;

/// <summary>
/// Xử lý lấy thông tin mã Static QR định danh ví kèm chữ ký số HMAC-SHA256.
/// </summary>
public class GetWalletQrHandler : IRequestHandler<GetWalletQrQuery, WalletQrDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IWalletQrService _walletQrService;
    private readonly IUserContactGateway? _userContactGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<GetWalletQrHandler> _logger;

    public GetWalletQrHandler(
        IWalletRepository walletRepository,
        IWalletQrService walletQrService,
        IUnitOfWork unitOfWork,
        ILogger<GetWalletQrHandler> logger,
        IUserContactGateway? userContactGateway = null)
    {
        _walletRepository = walletRepository;
        _walletQrService = walletQrService;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _userContactGateway = userContactGateway;
    }

    public async Task<WalletQrDto> Handle(GetWalletQrQuery request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            wallet = Domain.Entities.Wallet.Create(request.UserId, 0m);
            await _walletRepository.AddAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var qrData = _walletQrService.GenerateStaticQrPayload(request.UserId, wallet.Id);
        var qrUrl = _walletQrService.BuildQrImageUrl(qrData, 250);

        string userName = "Khách hàng SPACEIN";
        if (_userContactGateway != null)
        {
            var contact = await _userContactGateway.GetUserContactAsync(request.UserId, cancellationToken);
            if (!string.IsNullOrWhiteSpace(contact?.FullName))
            {
                userName = contact.FullName;
            }
        }

        // Định dạng mã số thẻ ví hiển thị (4 nhóm 4 chữ số dựa trên WalletId)
        var rawHex = wallet.Id.ToString("N").ToUpperInvariant();
        var cardNumber = $"{rawHex[..4]} {rawHex[4..8]} {rawHex[8..12]} {rawHex[12..16]}";

        _logger.LogInformation("Đã tạo mã Static QR ví cho người dùng {UserId}, WalletId: {WalletId}", request.UserId, wallet.Id);

        return new WalletQrDto(
            WalletId: wallet.Id,
            UserId: request.UserId,
            UserName: userName,
            CardNumber: cardNumber,
            QrData: qrData,
            QrUrl: qrUrl);
    }
}

