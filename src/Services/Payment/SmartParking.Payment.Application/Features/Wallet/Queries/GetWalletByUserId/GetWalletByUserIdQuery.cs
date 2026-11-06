using MediatR;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletByUserId;

/// <summary>
/// Truy vấn lấy thông tin ví của người dùng theo UserId (tự động khởi tạo ví mới với số dư 0 VND nếu chưa có).
/// </summary>
public record GetWalletByUserIdQuery(Guid UserId) : IRequest<WalletDto>;

/// <summary>
/// Xử lý truy vấn thông tin ví người dùng.
/// </summary>
public class GetWalletByUserIdHandler : IRequestHandler<GetWalletByUserIdQuery, WalletDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPinHasher _pinHasher;

    public GetWalletByUserIdHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        IPinHasher pinHasher)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _pinHasher = pinHasher;
    }

    public async Task<WalletDto> Handle(GetWalletByUserIdQuery request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);

        if (wallet == null)
        {
            wallet = Domain.Entities.Wallet.Create(request.UserId, 0m);
            await _walletRepository.AddAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var todaySpent = await _walletRepository.GetDailySpentAmountAsync(wallet.Id, DateTime.UtcNow.Date, cancellationToken);
        return WalletDto.FromEntity(wallet, todaySpent);
    }
}

