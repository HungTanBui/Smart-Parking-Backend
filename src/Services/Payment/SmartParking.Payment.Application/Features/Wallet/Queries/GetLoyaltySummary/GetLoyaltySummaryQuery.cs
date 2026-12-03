using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltySummary;

/// <summary>
/// Query to retrieve the authenticated user's loyalty point balance, tier, and earn/redeem rates.
/// </summary>
/// <param name="UserId">User identifier.</param>
public sealed record GetLoyaltySummaryQuery(Guid UserId) : IRequest<LoyaltySummaryDto>;

/// <summary>
/// Handles retrieving the user's loyalty summary (auto-creating a wallet if none exists yet).
/// </summary>
public class GetLoyaltySummaryQueryHandler : IRequestHandler<GetLoyaltySummaryQuery, LoyaltySummaryDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of <see cref="GetLoyaltySummaryQueryHandler"/>.
    /// </summary>
    /// <param name="walletRepository">Wallet repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    public GetLoyaltySummaryQueryHandler(IWalletRepository walletRepository, IUnitOfWork unitOfWork)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Returns the loyalty summary for <paramref name="request"/>.<c>UserId</c>.
    /// </summary>
    /// <param name="request">Query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The <see cref="LoyaltySummaryDto"/>.</returns>
    public async Task<LoyaltySummaryDto> Handle(GetLoyaltySummaryQuery request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            wallet = Domain.Entities.Wallet.Create(request.UserId);
            await _walletRepository.AddAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return LoyaltySummaryDto.FromWallet(wallet);
    }
}
