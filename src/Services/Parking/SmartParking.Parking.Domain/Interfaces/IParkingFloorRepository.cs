using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>Floors of a lot. Every method only sees active (not deleted) floors.</summary>
public interface IParkingFloorRepository
{
    Task<IReadOnlyList<ParkingFloor>> GetByLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>Tracked floor of the given lot, or null.</summary>
    Task<ParkingFloor?> GetAsync(Guid lotId, Guid floorId, CancellationToken cancellationToken = default);

    Task<bool> FloorNumberExistsAsync(Guid lotId, int floorNumber, Guid? excludeFloorId, CancellationToken cancellationToken = default);

    Task<int> CountByLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    Task AddAsync(ParkingFloor floor, CancellationToken cancellationToken = default);
}
