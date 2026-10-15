using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Domain.Interfaces;

public interface IVehicleRepository
{
    Task<Entities.Vehicle?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Entities.Vehicle?> GetByCodeAsync(string vehicleCode, CancellationToken ct = default);
    Task<Entities.Vehicle?> GetByIdOrCodeAsync(string idOrCode, CancellationToken ct = default);
    Task<Entities.Vehicle?> GetByNormalizedLicensePlateAsync(string normalizedPlate, CancellationToken ct = default);
    Task<IReadOnlyList<Entities.Vehicle>> GetActiveVehiclesByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<bool> ExistsActiveLicensePlateAsync(string normalizedPlate, Guid? excludeVehicleId = null, CancellationToken ct = default);
    Task AddAsync(Entities.Vehicle vehicle, CancellationToken ct = default);
    void Update(Entities.Vehicle vehicle);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
