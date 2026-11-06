using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletTransactions;

/// <summary>
/// Truy vấn danh sách lịch sử giao dịch ví của người dùng có phân trang và lọc theo loại giao dịch.
/// </summary>
public record GetWalletTransactionsQuery(
    Guid UserId,
    int Page = 1,
    int PageSize = 20,
    WalletTransactionType? Type = null) : IRequest<PagedWalletTransactionsDto>;

/// <summary>
/// Xử lý truy vấn danh sách giao dịch ví.
/// </summary>
public class GetWalletTransactionsHandler : IRequestHandler<GetWalletTransactionsQuery, PagedWalletTransactionsDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;

    public GetWalletTransactionsHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedWalletTransactionsDto> Handle(GetWalletTransactionsQuery request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);

        if (wallet == null)
        {
            wallet = Domain.Entities.Wallet.Create(request.UserId, 0m);
            await _walletRepository.AddAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 20 : (request.PageSize > 100 ? 100 : request.PageSize);

        var items = await _walletRepository.GetTransactionsByWalletIdAsync(
            wallet.Id,
            page,
            pageSize,
            request.Type,
            cancellationToken);

        var totalCount = await _walletRepository.CountTransactionsByWalletIdAsync(
            wallet.Id,
            request.Type,
            cancellationToken);

        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);

        var dtos = items.Select(WalletTransactionDto.FromEntity).ToList();

        return new PagedWalletTransactionsDto(
            Items: dtos,
            TotalCount: totalCount,
            Page: page,
            PageSize: pageSize,
            TotalPages: totalPages);
    }
}

