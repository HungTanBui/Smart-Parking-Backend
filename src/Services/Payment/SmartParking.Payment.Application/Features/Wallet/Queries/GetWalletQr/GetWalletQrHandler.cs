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
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<GetWalletQrHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetWalletQrHandler"/> class.
    /// </summary>
    /// <param name="walletRepository">Wallet repository.</param>
    /// <param name="walletQrService">Wallet QR payload generator.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="userContactGateway">Optional user contact gateway (kept for constructor compatibility).</param>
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
        _ = userContactGateway;
    }

    /// <summary>
    /// Retrieves or creates the user's wallet and returns its signed static QR payload.
    /// </summary>
    /// <param name="request">Query containing the user ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The signed QR payload DTO.</returns>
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

        _logger.LogInformation("Đã tạo mã Static QR ví cho người dùng {UserId}, WalletId: {WalletId}", request.UserId, wallet.Id);

        return new WalletQrDto(QrData: qrData);
    }
}

