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
/// Xử lý truy vấn danh sách giao dịch ví, đồng thời liên kết <c>PaymentId</c> cho biên lai / hóa đơn VAT.
/// </summary>
public class GetWalletTransactionsHandler : IRequestHandler<GetWalletTransactionsQuery, PagedWalletTransactionsDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPaymentRepository? _paymentRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetWalletTransactionsHandler"/>.
    /// </summary>
    public GetWalletTransactionsHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        IPaymentRepository? paymentRepository = null)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _paymentRepository = paymentRepository;
    }

    /// <summary>
    /// Queries paginated wallet transactions and maps associated payment transaction IDs.
    /// </summary>
    /// <param name="request">Pagination and type filter criteria.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged wallet transaction DTOs.</returns>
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

        var paymentIdLookup = await BuildPaymentIdLookupAsync(request.UserId, items, cancellationToken);
        var dtos = items
            .Select(tx => WalletTransactionDto.FromEntity(
                tx,
                !string.IsNullOrWhiteSpace(tx.ReferenceId) && paymentIdLookup.TryGetValue(tx.ReferenceId, out var pid)
                    ? pid
                    : null))
            .ToList();

        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);

        return new PagedWalletTransactionsDto(
            Items: dtos,
            TotalCount: totalCount,
            Page: page,
            PageSize: pageSize,
            TotalPages: totalPages);
    }

    private async Task<Dictionary<string, Guid>> BuildPaymentIdLookupAsync(
        Guid userId,
        IReadOnlyList<Domain.Entities.WalletTransaction> items,
        CancellationToken cancellationToken)
    {
        var lookup = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        if (_paymentRepository == null || items.Count == 0)
        {
            return lookup;
        }

        var references = items
            .Select(x => x.ReferenceId)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (references.Length == 0)
        {
            return lookup;
        }

        var matchedPayments = await _paymentRepository.GetByUserIdAndReferencesAsync(userId, references, cancellationToken);
        foreach (var payment in matchedPayments)
        {
            if (!string.IsNullOrWhiteSpace(payment.TransactionReference))
            {
                lookup.TryAdd(payment.TransactionReference, payment.Id);
            }

            if (!string.IsNullOrWhiteSpace(payment.OrderReferenceId))
            {
                lookup.TryAdd(payment.OrderReferenceId, payment.Id);
            }
        }

        return lookup;
    }
}
