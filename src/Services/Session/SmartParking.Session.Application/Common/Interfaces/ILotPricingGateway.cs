using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Pricing;

namespace SmartParking.Session.Application.Common.Interfaces;

/// <summary>
/// Tariff in force for a lot as Parking reports it. <see cref="HasTariff"/> is false when the lot has no tariff version
/// yet; <see cref="Pricing"/> then holds the default tariff, which check-in would also lock.
/// <see cref="PeakWindows"/> is the lot's weekly peak schedule (empty or null when none / older Parking).
/// </summary>
public sealed record LotPricingResult(
    bool Found,
    bool HasTariff,
    Guid ParkingLotId,
    SessionPricingSnapshot Pricing,
    decimal MaxDynamicMultiplier,
    IReadOnlyList<PeakWindowSpec>? PeakWindows = null);

/// <summary>
/// Reads a lot's tariff from the Parking service without touching any slot, for fee estimates.
/// Kept apart from <see cref="IParkingLotGrpcGateway"/> so check-in and check-out code and their test doubles stay unchanged.
/// </summary>
public interface ILotPricingGateway
{
    /// <summary>
    /// Fetches the tariff in force for an active lot.
    /// </summary>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The lot's tariff, or <c>Found = false</c> when the lot does not exist or is not active.</returns>
    /// <exception cref="Exceptions.ServiceUnavailableException">Parking cannot be reached.</exception>
    Task<LotPricingResult> GetLotPricingAsync(Guid parkingLotId, CancellationToken cancellationToken = default);
}
