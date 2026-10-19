using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Domain.Interfaces;

/// <summary>
/// All lookups return ACTIVE vehicles only: soft-deleted vehicles behave as if they did not exist
/// (a plate - and therefore a VehicleCode - can be registered again after deletion).
/// </summary>
public interface IVehicleRepository
{
    Task<Entities.Vehicle?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Entities.Vehicle?> GetByCodeAsync(string vehicleCode, CancellationToken ct = default);
    Task<Entities.Vehicle?> GetByIdOrCodeAsync(string idOrCode, CancellationToken ct = default);
    Task<Entities.Vehicle?> GetByNormalizedLicensePlateAsync(string normalizedPlate, CancellationToken ct = default);
    Task<IReadOnlyList<Entities.Vehicle>> GetActiveVehiclesByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<int> CountActiveVehiclesByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<bool> ExistsActiveLicensePlateAsync(string normalizedPlate, Guid? excludeVehicleId = null, CancellationToken ct = default);
    Task AddAsync(Entities.Vehicle vehicle, CancellationToken ct = default);
    void Update(Entities.Vehicle vehicle);

    /// <summary>
    /// Persists changes. Throws <c>DuplicatePlateNumberException</c> (Application) when a unique index
    /// on active vehicles is violated (e.g. two concurrent registrations of the same plate).
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
