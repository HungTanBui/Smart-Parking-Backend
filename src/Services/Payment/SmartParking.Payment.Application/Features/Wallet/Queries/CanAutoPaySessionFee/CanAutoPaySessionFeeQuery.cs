using MediatR;
using SmartParking.Payment.Application.Features.Wallet.Commands.AuthorizeVehicleAutoPayment;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.CanAutoPaySessionFee;

/// <summary>Checks wallet eligibility for the estimated exit fee without charging the wallet.</summary>
public sealed record CanAutoPaySessionFeeQuery(Guid OwnerUserId, long AmountVnd) : IRequest<bool>;

/// <summary>Handles the read-only Auto-pay quote requested by Session Service.</summary>
public sealed class CanAutoPaySessionFeeHandler(IWalletRepository wallets) : IRequestHandler<CanAutoPaySessionFeeQuery, bool>
{
    /// <summary>Checks the owner's balance and spending limit for the estimated fee.</summary>
    /// <param name="request">The vehicle owner and estimated fee.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the wallet can currently cover the whole fee.</returns>
    public async Task<bool> Handle(CanAutoPaySessionFeeQuery request, CancellationToken cancellationToken)
    {
        if (request.AmountVnd <= 0) return false;

        var wallet = await wallets.GetByUserIdAsync(request.OwnerUserId, cancellationToken);
        return wallet != null && await VehicleAutoPaymentPolicy.CanCoverFeeAsync(wallet, request.AmountVnd, wallets, cancellationToken);
    }
}
