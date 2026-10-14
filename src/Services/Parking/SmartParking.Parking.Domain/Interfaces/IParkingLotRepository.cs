using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Domain.Interfaces;

public interface IParkingLotRepository
{
    Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ParkingLot?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<IEnumerable<ParkingLot>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<ParkingLot?> GetFullFacilityDetailsAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(ParkingLot lot, CancellationToken cancellationToken = default);
}
