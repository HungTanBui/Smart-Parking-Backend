using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>Zones of a lot. Every method only sees active (not deleted) zones.</summary>
public interface IParkingZoneRepository
{
    Task<IReadOnlyList<ParkingZone>> GetByFloorAsync(Guid floorId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ParkingZone>> GetByLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>Tracked zone of the given lot (with its floor), or null.</summary>
    Task<ParkingZone?> GetAsync(Guid lotId, Guid zoneId, CancellationToken cancellationToken = default);

    Task<bool> ZoneCodeExistsAsync(Guid lotId, string zoneCode, CancellationToken cancellationToken = default);

    Task AddAsync(ParkingZone zone, CancellationToken cancellationToken = default);
}
