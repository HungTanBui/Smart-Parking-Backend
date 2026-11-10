using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>
/// Repository quản lý truy xuất và cập nhật dữ liệu các ô đỗ xe (<see cref="ParkingSlot"/>).
/// </summary>
public interface IParkingSlotRepository
{
    /// <summary>Lấy thông tin chi tiết của một ô đỗ theo Id kèm tầng và khu vực.</summary>
    Task<ParkingSlot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Tìm ô đỗ xe dựa theo mã vị trí duy nhất (SlotCode, ví dụ: "F0-Z1-01").</summary>
    Task<ParkingSlot?> GetByCodeAsync(string slotCode, CancellationToken cancellationToken = default);

    /// <summary>Lấy danh sách các ô đỗ xe theo định danh tầng (FloorId).</summary>
    Task<IEnumerable<ParkingSlot>> GetSlotsByFloorAsync(Guid floorId, CancellationToken cancellationToken = default);
    /// <summary>Slots of the given floor number in the default lot (the oldest one = the seeded 3D lot).</summary>
    Task<IEnumerable<ParkingSlot>> GetSlotsByFloorNumberAsync(int floorNumber, CancellationToken cancellationToken = default);

    /// <summary>All slots of the default lot (the oldest one = the seeded 3D lot), as the 3D viewer expects.</summary>
    Task<IEnumerable<ParkingSlot>> GetAllSlotsAsync(CancellationToken cancellationToken = default);

    /// <summary>Lấy danh sách ô đỗ xe thuộc về một bãi đỗ xe cụ thể (ParkingLotId).</summary>
    Task<IEnumerable<ParkingSlot>> GetSlotsByLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>Đếm số lượng ô đỗ theo trạng thái cụ thể trong một bãi đỗ xe.</summary>
    Task<int> GetCountByStatusAsync(Guid lotId, SlotStatus status, CancellationToken cancellationToken = default);

    /// <summary>Slot counts per status for each lot, in one query. Lots without slots are absent from the result.</summary>
    Task<IReadOnlyDictionary<Guid, LotSlotCounts>> GetStatusCountsByLotsAsync(IReadOnlyCollection<Guid> lotIds, CancellationToken cancellationToken = default);

    // ── Slots of a given lot (active slots only) ────────────────────────

    /// <summary>Slots of the lot (with zone), optionally only one floor number, ordered by code.</summary>
    Task<IEnumerable<ParkingSlot>> GetSlotsOfLotAsync(Guid lotId, int? floorNumber, CancellationToken cancellationToken = default);

    /// <summary>Status changes of the lot's slots (deleted slots included) in [fromUtc, toUtc), oldest first.</summary>
    Task<IReadOnlyList<SlotStatusHistory>> GetStatusHistoryOfLotAsync(Guid lotId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ParkingSlot>> GetByZoneAsync(Guid zoneId, CancellationToken cancellationToken = default);

    /// <summary>Tracked slot of the given lot (with zone), or null.</summary>
    Task<ParkingSlot?> GetInLotAsync(Guid lotId, Guid slotId, CancellationToken cancellationToken = default);

    /// <summary>Tracked slots of the given lot matching the provided IDs (with floor and zone).</summary>
    Task<IReadOnlyList<ParkingSlot>> GetByIdsInLotAsync(Guid lotId, IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken = default);

    /// <summary>Tracked slots of the given floor in the given lot (with floor and zone).</summary>
    Task<IReadOnlyList<ParkingSlot>> GetTrackedByFloorInLotAsync(Guid lotId, Guid floorId, CancellationToken cancellationToken = default);

    /// <summary>Tracked slot with this code in the given lot (with floor and zone), or null.</summary>
    Task<ParkingSlot?> GetByCodeInLotAsync(Guid lotId, string slotCode, CancellationToken cancellationToken = default);

    /// <summary>How many lots have an active slot with this code (PATCH /slots/{code} without lotId must be unambiguous).</summary>
    Task<int> CountByCodeAsync(string slotCode, CancellationToken cancellationToken = default);

    Task<int> CountByLotAsync(Guid lotId, CancellationToken cancellationToken = default);
    Task<int> CountByFloorAsync(Guid floorId, CancellationToken cancellationToken = default);
    Task<int> CountByZoneAsync(Guid zoneId, CancellationToken cancellationToken = default);

    /// <summary>Active slot count per zone of the lot.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountByZoneOfLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Codes of the lot starting with <paramref name="codePrefix"/>, INCLUDING deleted slots
    /// (a deleted slot keeps its code, so new slots never reuse it).
    /// </summary>
    Task<IReadOnlyList<string>> GetCodesIncludingDeletedAsync(Guid lotId, string codePrefix, CancellationToken cancellationToken = default);

    /// <summary>Ghi lại lịch sử thay đổi trạng thái của ô đỗ xe vào DbContext.</summary>
    Task AddStatusHistoryAsync(SlotStatusHistory history, CancellationToken cancellationToken = default);

    /// <summary>Cập nhật thông tin thực thể ô đỗ xe vào DbContext.</summary>
    Task UpdateAsync(ParkingSlot slot, CancellationToken cancellationToken = default);

    /// <summary>Thêm mới một ô đỗ xe vào cơ sở dữ liệu.</summary>
    Task AddAsync(ParkingSlot slot, CancellationToken cancellationToken = default);

    /// <summary>Thêm hàng loạt ô đỗ xe vào cơ sở dữ liệu.</summary>
    Task AddRangeAsync(IEnumerable<ParkingSlot> slots, CancellationToken cancellationToken = default);

    /// <summary>Trả về danh sách ParkingLotId trong <paramref name="lotIds"/> có chứa ô sạc EV (SlotType.EV).</summary>
    Task<IReadOnlySet<Guid>> GetLotIdsWithEvSlotsAsync(IReadOnlyCollection<Guid> lotIds, CancellationToken cancellationToken = default);
}
