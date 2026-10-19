using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>Tariff versions of the lots. Versions are only added, never updated or deleted.</summary>
public interface ILotPricingRepository
{
    /// <summary>All versions of the lot, newest version first.</summary>
    Task<IReadOnlyList<LotPricingPolicy>> GetByLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>The version in force at <paramref name="atUtc"/> (latest EffectiveFrom ≤ T, then highest version), or null.</summary>
    Task<LotPricingPolicy?> GetEffectiveAsync(Guid lotId, DateTime atUtc, CancellationToken cancellationToken = default);

    Task<int> GetLatestVersionAsync(Guid lotId, CancellationToken cancellationToken = default);

    Task AddAsync(LotPricingPolicy policy, CancellationToken cancellationToken = default);
}
