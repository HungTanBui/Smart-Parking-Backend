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

    /// <summary>
    /// Computes aggregated slot status counts grouped by parking lot and floor in a single query.
    /// </summary>
    /// <param name="lotIds">Collection of parking lot identifiers to summarize.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of per-floor slot status counts.</returns>
    Task<IReadOnlyList<FloorSlotCounts>> GetStatusCountsByFloorsAsync(
        IReadOnlyCollection<Guid> lotIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FloorSlotCounts>>(Array.Empty<FloorSlotCounts>());

    // ── Slots of a given lot (active slots only) ────────────────────────

    /// <summary>Slots of the lot (with zone), optionally only one floor number, ordered by code.</summary>
    Task<IEnumerable<ParkingSlot>> GetSlotsOfLotAsync(Guid lotId, int? floorNumber, CancellationToken cancellationToken = default);

    /// <summary>Status changes of the lot's slots (deleted slots included) in [fromUtc, toUtc), oldest first.</summary>
    Task<IReadOnlyList<SlotStatusHistory>> GetStatusHistoryOfLotAsync(Guid lotId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    /// <summary>Returns UTC timestamps of all slot status transitions for the given parking lot (deleted slots included).</summary>
    Task<IReadOnlyList<DateTime>> GetStatusHistoryTimestampsOfLotAsync(Guid lotId, CancellationToken cancellationToken = default);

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

    /// <summary>
    /// Counts active effective penalty slots in a lot (individual penalty slots or slots in a penalty zone),
    /// optionally excluding one slot or simulating un-flagging one penalty zone.
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="excludeSlotId">Optional slot identifier excluded from the count.</param>
    /// <param name="unflaggedZoneId">Optional zone identifier treated as non-penalty for the count.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of effective penalty slots matching the criteria.</returns>
    Task<int> CountEffectivePenaltySlotsAsync(
        Guid lotId,
        Guid? excludeSlotId = null,
        Guid? unflaggedZoneId = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    /// <summary>Active slot count per zone of the lot.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountByZoneOfLotAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Codes of the lot starting with <paramref name="codePrefix"/>, INCLUDING deleted slots
    /// (a deleted slot keeps its code, so new slots never reuse it).
    /// </summary>
    Task<IReadOnlyList<string>> GetCodesIncludingDeletedAsync(Guid lotId, string codePrefix, CancellationToken cancellationToken = default);

    /// <summary>Ghi lại lịch sử thay đổi trạng thái của ô đỗ xe vào DbContext.</summary>
    /// <summary>Checks the status history for a previously committed operation on a slot.</summary>
    /// <param name="slotId">Slot identifier.</param>
    /// <param name="reason">Operation marker stored in the status history.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the marker exists.</returns>
    Task<bool> HasStatusHistoryAsync(Guid slotId, string reason, CancellationToken cancellationToken = default);

    Task AddStatusHistoryAsync(SlotStatusHistory history, CancellationToken cancellationToken = default);

    /// <summary>Cập nhật thông tin thực thể ô đỗ xe vào DbContext.</summary>
    Task UpdateAsync(ParkingSlot slot, CancellationToken cancellationToken = default);

    /// <summary>Thêm mới một ô đỗ xe vào cơ sở dữ liệu.</summary>
    Task AddAsync(ParkingSlot slot, CancellationToken cancellationToken = default);

    /// <summary>Thêm hàng loạt ô đỗ xe vào cơ sở dữ liệu.</summary>
    Task AddRangeAsync(IEnumerable<ParkingSlot> slots, CancellationToken cancellationToken = default);

    /// <summary>Trả về danh sách ParkingLotId trong <paramref name="lotIds"/> có chứa ô sạc EV (SlotType.EV).</summary>
    Task<IReadOnlySet<Guid>> GetLotIdsWithEvSlotsAsync(IReadOnlyCollection<Guid> lotIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves active slots currently in <see cref="SlotStatus.Reserved"/> whose hold expiration
    /// timestamp (<see cref="ParkingSlot.ReservedUntil"/>) has elapsed at or before <paramref name="nowUtc"/>.
    /// Manual holds without an expiration timestamp are excluded.
    /// </summary>
    /// <param name="nowUtc">Reference UTC timestamp.</param>
    /// <param name="limit">Maximum number of slots to fetch per batch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Tracked expired reserved slots with floor and zone navigation properties loaded.</returns>
    Task<IReadOnlyList<ParkingSlot>> GetExpiredReservedSlotsAsync(DateTime nowUtc, int limit = 100, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically acquires or extends a reservation hold in SQL when the slot is free, expired, already held by the
    /// same reservation, or uniquely matched by legacy owner/plate metadata.
    /// </summary>
    /// <param name="slotId">Target slot identifier.</param>
    /// <param name="reservationId">Owning reservation or subscription identifier.</param>
    /// <param name="userId">Customer user identifier.</param>
    /// <param name="plateNumber">Vehicle plate number to record on the slot hold.</param>
    /// <param name="expectedLegacyPlate">Exact existing plate stored on a legacy hold without reservation ownership.</param>
    /// <param name="reservedUntilUtc">Hold expiration timestamp in UTC.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if SQL updated one row, <c>false</c> if refused by ownership/status guard, or <c>null</c> when unsupported by the backing store.</returns>
    Task<bool?> TryAcquireOrExtendHoldSqlAsync(
        Guid slotId,
        Guid? reservationId,
        Guid userId,
        string? plateNumber,
        string? expectedLegacyPlate,
        DateTime reservedUntilUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically releases a held slot in SQL only when still in <see cref="SlotStatus.Reserved"/> and owned by the caller reservation or legacy plate.
    /// </summary>
    /// <param name="slotId">Target slot identifier.</param>
    /// <param name="reservationId">Reservation identifier requesting release, if known.</param>
    /// <param name="expectedLegacyPlate">Exact existing plate required when releasing a legacy hold without reservation ID.</param>
    /// <param name="targetStatus">Target status (e.g., Available or queued Safety Switch status).</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if SQL updated one row, <c>false</c> if refused, or <c>null</c> when unsupported by the backing store.</returns>
    Task<bool?> TryReleaseHoldSqlAsync(
        Guid slotId,
        Guid? reservationId,
        string? expectedLegacyPlate,
        SlotStatus targetStatus,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically releases an expired hold in SQL only if its owner reservation and expiration timestamp have not been renewed concurrently.
    /// </summary>
    /// <param name="slotId">Target slot identifier.</param>
    /// <param name="expectedReservationId">Expected reservation owner at scan time (may be null for legacy holds).</param>
    /// <param name="expectedReservedUntilUtc">Expected hold expiration timestamp observed at scan time.</param>
    /// <param name="nowUtc">Cutoff UTC timestamp.</param>
    /// <param name="targetStatus">Target status (Available or queued Safety Switch status).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if SQL updated one row, <c>false</c> if modified concurrently, or <c>null</c> when unsupported by the backing store.</returns>
    Task<bool?> TryReleaseExpiredHoldSqlAsync(
        Guid slotId,
        Guid? expectedReservationId,
        DateTime expectedReservedUntilUtc,
        DateTime nowUtc,
        SlotStatus targetStatus,
        CancellationToken cancellationToken = default);
}
