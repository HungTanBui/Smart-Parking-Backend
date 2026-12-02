using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyVouchers;

/// <summary>
/// Query to retrieve all loyalty discount vouchers redeemed by the authenticated user.
/// </summary>
/// <param name="UserId">Authenticated user identifier.</param>
public sealed record GetLoyaltyVouchersQuery(Guid UserId) : IRequest<IReadOnlyList<LoyaltyVoucherDto>>;

/// <summary>
/// Handles retrieving the user's redeemed loyalty vouchers.
/// </summary>
public class GetLoyaltyVouchersQueryHandler : IRequestHandler<GetLoyaltyVouchersQuery, IReadOnlyList<LoyaltyVoucherDto>>
{
    private readonly ILoyaltyRepository _loyaltyRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetLoyaltyVouchersQueryHandler"/>.
    /// </summary>
    /// <param name="loyaltyRepository">Loyalty repository.</param>
    public GetLoyaltyVouchersQueryHandler(ILoyaltyRepository loyaltyRepository)
    {
        _loyaltyRepository = loyaltyRepository;
    }

    /// <summary>
    /// Executes the query and maps user vouchers to DTOs, newest first.
    /// </summary>
    /// <param name="request">Query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="LoyaltyVoucherDto"/>.</returns>
    public async Task<IReadOnlyList<LoyaltyVoucherDto>> Handle(GetLoyaltyVouchersQuery request, CancellationToken cancellationToken)
    {
        // TODO: Add pagination or a cap to GetVouchersByUserIdAsync so redeemed vouchers do not grow unbounded in a single response.
        var vouchers = await _loyaltyRepository.GetVouchersByUserIdAsync(request.UserId, cancellationToken);
        return vouchers.Select(LoyaltyVoucherDto.FromEntity).ToList();
    }
}
