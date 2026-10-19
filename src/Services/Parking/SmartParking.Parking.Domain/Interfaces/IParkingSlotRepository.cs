using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Interfaces;

public interface IParkingSlotRepository
{
    Task<ParkingSlot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ParkingSlot?> GetByCodeAsync(string slotCode, CancellationToken cancellationToken = default);
    Task<IEnumerable<ParkingSlot>> GetSlotsByFloorAsync(Guid floorId, CancellationToken cancellationToken = default);
    Task<IEnumerable<ParkingSlot>> GetSlotsByFloorNumberAsync(int floorNumber, CancellationToken cancellationToken = default);
    Task<IEnumerable<ParkingSlot>> GetAllSlotsAsync(CancellationToken cancellationToken = default);
    Task<IEnumerable<ParkingSlot>> GetSlotsByLotAsync(Guid lotId, CancellationToken cancellationToken = default);
    Task<int> GetCountByStatusAsync(Guid lotId, SlotStatus status, CancellationToken cancellationToken = default);

    /// <summary>Slot counts per status for each lot, in one query. Lots without slots are absent from the result.</summary>
    Task<IReadOnlyDictionary<Guid, LotSlotCounts>> GetStatusCountsByLotsAsync(IReadOnlyCollection<Guid> lotIds, CancellationToken cancellationToken = default);
    Task UpdateAsync(ParkingSlot slot, CancellationToken cancellationToken = default);
    Task AddAsync(ParkingSlot slot, CancellationToken cancellationToken = default);
    Task AddRangeAsync(IEnumerable<ParkingSlot> slots, CancellationToken cancellationToken = default);
}
