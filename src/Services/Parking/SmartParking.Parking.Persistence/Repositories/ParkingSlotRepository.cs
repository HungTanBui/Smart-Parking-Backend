using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

/// <summary>
/// Intermediate grouped slot projection used to compute driver and penalty slot counts.
/// </summary>
/// <param name="ParkingLotId">Owning parking lot identifier.</param>
/// <param name="FloorId">Owning floor identifier (or <see cref="Guid.Empty"/> for lot-level aggregation).</param>
/// <param name="Status">Persisted slot status.</param>
/// <param name="FloorStatus">Parent floor status.</param>
/// <param name="IsExpiredHold">Whether the slot has an expired reservation hold.</param>
/// <param name="IsPenaltySlot">Whether the slot itself is flagged as a penalty slot.</param>
/// <param name="IsPenaltyZone">Whether the slot's zone is flagged as a penalty zone.</param>
/// <param name="Count">Number of slots in this group.</param>
public readonly record struct SlotStatusGroupRow(
    Guid ParkingLotId,
    Guid FloorId,
    SlotStatus Status,
    FloorStatus FloorStatus,
    bool IsExpiredHold,
    bool IsPenaltySlot,
    bool IsPenaltyZone,
    int Count);

/// <summary>
/// Triển khai truy xuất và cập nhật dữ liệu các ô đỗ xe qua Entity Framework Core.
/// </summary>
public class ParkingSlotRepository : IParkingSlotRepository
{
    private readonly ParkingDbContext _context;

    public ParkingSlotRepository(ParkingDbContext context)
    {
        _context = context;
    }

    // The default lot is the oldest one (the seeded 3D lot): old endpoints without lotId only show its slots
    private IQueryable<Guid> DefaultLotId() =>
        _context.ParkingLots.OrderBy(l => l.CreatedAt).ThenBy(l => l.Id).Select(l => l.Id).Take(1);

    /// <summary>Lấy thông tin chi tiết của một ô đỗ theo Id kèm tầng và khu vực.</summary>
    public async Task<ParkingSlot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <summary>Tìm ô đỗ xe dựa theo mã vị trí duy nhất (SlotCode, ví dụ: "F0-Z1-01").</summary>
    public async Task<ParkingSlot?> GetByCodeAsync(string slotCode, CancellationToken cancellationToken = default)
    {
        var normalized = slotCode.Trim().ToUpperInvariant();
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.SlotCode == normalized, cancellationToken);
    }

    /// <summary>Lấy danh sách các ô đỗ xe theo định danh tầng (FloorId).</summary>
    public async Task<IEnumerable<ParkingSlot>> GetSlotsByFloorAsync(Guid floorId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.FloorId == floorId)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lấy danh sách các ô đỗ xe theo số thứ tự tầng (FloorNumber).</summary>
    public async Task<IEnumerable<ParkingSlot>> GetSlotsByFloorNumberAsync(int floorNumber, CancellationToken cancellationToken = default)
    {
        var defaultLotId = DefaultLotId();
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => defaultLotId.Contains(x.ParkingLotId))
            .Where(x => x.Floor != null && x.Floor.FloorNumber == floorNumber)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lấy toàn bộ danh sách ô đỗ xe trong hệ thống kèm thông tin tầng và khu vực.</summary>
    public async Task<IEnumerable<ParkingSlot>> GetAllSlotsAsync(CancellationToken cancellationToken = default)
    {
        var defaultLotId = DefaultLotId();
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => defaultLotId.Contains(x.ParkingLotId))
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lấy danh sách ô đỗ xe thuộc về một bãi đỗ xe cụ thể (ParkingLotId).</summary>
    public async Task<IEnumerable<ParkingSlot>> GetSlotsByLotAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.ParkingLotId == lotId)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Đếm số lượng ô đỗ theo trạng thái cụ thể trong một bãi đỗ xe.</summary>
    public async Task<int> GetCountByStatusAsync(Guid lotId, SlotStatus status, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .CountAsync(x => x.ParkingLotId == lotId && x.Status == status, cancellationToken);
    }

    /// <summary>
    /// Computes aggregated slot status counts grouped by parking lot ID, adjusting for floor maintenance and expired holds,
    /// while separating effective penalty slots from driver-facing capacity and availability.
    /// </summary>
    /// <param name="lotIds">Collection of parking lot IDs to summarize.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary mapping each parking lot ID to its <see cref="LotSlotCounts"/>.</returns>
    public async Task<IReadOnlyDictionary<Guid, LotSlotCounts>> GetStatusCountsByLotsAsync(
        IReadOnlyCollection<Guid> lotIds, CancellationToken cancellationToken = default)
    {
        if (lotIds.Count == 0)
        {
            return new Dictionary<Guid, LotSlotCounts>();
        }

        var nowUtc = DateTime.UtcNow;
        var grouped = await _context.ParkingSlots
            .AsNoTracking()
            .Where(x => lotIds.Contains(x.ParkingLotId))
            .GroupBy(x => new
            {
                x.ParkingLotId,
                x.Status,
                FloorStatus = x.Floor.Status,
                IsExpiredHold = x.Status == SlotStatus.Reserved && x.ReservedUntil != null && x.ReservedUntil <= nowUtc,
                x.IsPenaltySlot,
                IsPenaltyZone = x.Zone.IsPenaltyZone
            })
            .Select(g => new
            {
                g.Key.ParkingLotId,
                g.Key.Status,
                g.Key.FloorStatus,
                g.Key.IsExpiredHold,
                g.Key.IsPenaltySlot,
                g.Key.IsPenaltyZone,
                Count = g.Count()
            })
            .ToListAsync(cancellationToken);

        var rows = grouped.Select(r => new SlotStatusGroupRow(
            r.ParkingLotId,
            Guid.Empty,
            r.Status,
            r.FloorStatus,
            r.IsExpiredHold,
            r.IsPenaltySlot,
            r.IsPenaltyZone,
            r.Count));

        return AggregateLotCounts(rows, nowUtc);
    }

    /// <summary>
    /// Computes aggregated slot status counts grouped by parking lot and floor, adjusting for floor maintenance and expired holds,
    /// while separating effective penalty slots from driver-facing capacity and availability.
    /// </summary>
    /// <param name="lotIds">Collection of parking lot IDs to summarize.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="FloorSlotCounts"/> for each floor that contains active slots.</returns>
    public async Task<IReadOnlyList<FloorSlotCounts>> GetStatusCountsByFloorsAsync(
        IReadOnlyCollection<Guid> lotIds, CancellationToken cancellationToken = default)
    {
        if (lotIds.Count == 0)
        {
            return Array.Empty<FloorSlotCounts>();
        }

        var nowUtc = DateTime.UtcNow;
        var grouped = await _context.ParkingSlots
            .AsNoTracking()
            .Where(x => lotIds.Contains(x.ParkingLotId))
            .GroupBy(x => new
            {
                x.ParkingLotId,
                x.FloorId,
                x.Status,
                FloorStatus = x.Floor.Status,
                IsExpiredHold = x.Status == SlotStatus.Reserved && x.ReservedUntil != null && x.ReservedUntil <= nowUtc,
                x.IsPenaltySlot,
                IsPenaltyZone = x.Zone.IsPenaltyZone
            })
            .Select(g => new
            {
                g.Key.ParkingLotId,
                g.Key.FloorId,
                g.Key.Status,
                g.Key.FloorStatus,
                g.Key.IsExpiredHold,
                g.Key.IsPenaltySlot,
                g.Key.IsPenaltyZone,
                Count = g.Count()
            })
            .ToListAsync(cancellationToken);

        var rows = grouped.Select(r => new SlotStatusGroupRow(
            r.ParkingLotId,
            r.FloorId,
            r.Status,
            r.FloorStatus,
            r.IsExpiredHold,
            r.IsPenaltySlot,
            r.IsPenaltyZone,
            r.Count));

        return AggregateFloorCounts(rows, nowUtc);
    }

    /// <summary>
    /// Aggregates grouped slot rows into per-lot driver and penalty counts.
    /// </summary>
    /// <param name="grouped">Grouped slot rows.</param>
    /// <param name="nowUtc">Reference UTC timestamp for expired holds.</param>
    /// <returns>Dictionary mapping each parking lot ID to its <see cref="LotSlotCounts"/>.</returns>
    public static IReadOnlyDictionary<Guid, LotSlotCounts> AggregateLotCounts(
        IEnumerable<SlotStatusGroupRow> grouped,
        DateTime nowUtc)
    {
        // Free slots of a floor under maintenance count as Maintenance (same status as the maps show);
        // expired holds revert to Available; penalty slots are counted separately so they never inflate driver availability.
        return ResolveEffectiveRows(grouped, nowUtc)
            .GroupBy(r => r.ParkingLotId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var regularRows = g.Where(r => !r.IsPenalty).ToList();
                    var penaltyRows = g.Where(r => r.IsPenalty).ToList();
                    int Count(SlotStatus status) => regularRows.Where(r => r.Status == status).Sum(r => r.Count);

                    return new LotSlotCounts(
                        Total: regularRows.Sum(r => r.Count),
                        Available: Count(SlotStatus.Available),
                        Reserved: Count(SlotStatus.Reserved),
                        Occupied: Count(SlotStatus.Occupied),
                        Maintenance: Count(SlotStatus.Maintenance),
                        Unavailable: Count(SlotStatus.Unavailable),
                        PenaltySlotCount: penaltyRows.Sum(r => r.Count),
                        AvailablePenaltySlotCount: penaltyRows.Where(r => r.Status == SlotStatus.Available).Sum(r => r.Count));
                });
    }

    /// <summary>
    /// Aggregates grouped slot rows into per-floor driver and penalty counts.
    /// </summary>
    /// <param name="grouped">Grouped slot rows.</param>
    /// <param name="nowUtc">Reference UTC timestamp for expired holds.</param>
    /// <returns>List of <see cref="FloorSlotCounts"/>.</returns>
    public static IReadOnlyList<FloorSlotCounts> AggregateFloorCounts(
        IEnumerable<SlotStatusGroupRow> grouped,
        DateTime nowUtc)
    {
        return ResolveEffectiveRows(grouped, nowUtc)
            .GroupBy(r => new { r.ParkingLotId, r.FloorId })
            .Select(g =>
            {
                var regularRows = g.Where(r => !r.IsPenalty).ToList();
                var penaltyRows = g.Where(r => r.IsPenalty).ToList();
                int Count(SlotStatus status) => regularRows.Where(r => r.Status == status).Sum(r => r.Count);

                return new FloorSlotCounts(
                    ParkingLotId: g.Key.ParkingLotId,
                    FloorId: g.Key.FloorId,
                    Total: regularRows.Sum(r => r.Count),
                    Available: Count(SlotStatus.Available),
                    Reserved: Count(SlotStatus.Reserved),
                    Occupied: Count(SlotStatus.Occupied),
                    Maintenance: Count(SlotStatus.Maintenance),
                    Unavailable: Count(SlotStatus.Unavailable),
                    PenaltySlotCount: penaltyRows.Sum(r => r.Count),
                    AvailablePenaltySlotCount: penaltyRows.Where(r => r.Status == SlotStatus.Available).Sum(r => r.Count));
            })
            .ToList();
    }

    private static IEnumerable<(Guid ParkingLotId, Guid FloorId, SlotStatus Status, bool IsPenalty, int Count)> ResolveEffectiveRows(
        IEnumerable<SlotStatusGroupRow> grouped,
        DateTime nowUtc)
    {
        return grouped.Select(r => (
            r.ParkingLotId,
            r.FloorId,
            Status: ParkingSlot.EffectiveStatus(r.Status, r.FloorStatus, r.IsExpiredHold ? nowUtc : null, nowUtc),
            IsPenalty: r.IsPenaltySlot || r.IsPenaltyZone,
            r.Count));
    }

    public async Task<IEnumerable<ParkingSlot>> GetSlotsOfLotAsync(Guid lotId, int? floorNumber, CancellationToken cancellationToken = default)
    {
        var query = _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.ParkingLotId == lotId);

        if (floorNumber.HasValue)
        {
            query = query.Where(x => x.Floor.FloorNumber == floorNumber.Value);
        }

        return await query.OrderBy(x => x.SlotCode).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Returns ordered slot status transition history records for a parking lot within a UTC time window.
    /// </summary>
    /// <param name="lotId">Target parking lot ID.</param>
    /// <param name="fromUtc">Inclusive lower UTC timestamp bound.</param>
    /// <param name="toUtc">Exclusive upper UTC timestamp bound.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Chronologically ordered list of <see cref="SlotStatusHistory"/> entries.</returns>
    public async Task<IReadOnlyList<SlotStatusHistory>> GetStatusHistoryOfLotAsync(
        Guid lotId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        return await _context.SlotStatusHistories
            .AsNoTracking()
            .Where(h => h.ChangedAt >= fromUtc && h.ChangedAt < toUtc
                && _context.ParkingSlots.IgnoreQueryFilters()
                    .Any(s => s.Id == h.SlotId && s.ParkingLotId == lotId))
            .OrderBy(h => h.ChangedAt)
            .ThenBy(h => h.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Returns UTC timestamps of all status history transitions for a parking lot without loading full history entities.
    /// </summary>
    /// <param name="lotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of UTC transition timestamps.</returns>
    public async Task<IReadOnlyList<DateTime>> GetStatusHistoryTimestampsOfLotAsync(
        Guid lotId,
        CancellationToken cancellationToken = default)
    {
        var slotIds = await _context.ParkingSlots.IgnoreQueryFilters()
            .Where(s => s.ParkingLotId == lotId)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        if (slotIds.Count == 0)
        {
            return Array.Empty<DateTime>();
        }

        return await _context.SlotStatusHistories
            .AsNoTracking()
            .Where(h => slotIds.Contains(h.SlotId))
            .Select(h => h.ChangedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ParkingSlot>> GetByZoneAsync(Guid zoneId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Zone)
            .Where(x => x.ZoneId == zoneId)
            .OrderBy(x => x.SlotNumber)
            .ThenBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<ParkingSlot?> GetInLotAsync(Guid lotId, Guid slotId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.ParkingLotId == lotId && x.Id == slotId, cancellationToken);
    }

    public async Task<IReadOnlyList<ParkingSlot>> GetByIdsInLotAsync(Guid lotId, IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken = default)
    {
        if (slotIds.Count == 0)
        {
            return Array.Empty<ParkingSlot>();
        }

        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.ParkingLotId == lotId && slotIds.Contains(x.Id))
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ParkingSlot>> GetTrackedByFloorInLotAsync(Guid lotId, Guid floorId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.ParkingLotId == lotId && x.FloorId == floorId)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<ParkingSlot?> GetByCodeInLotAsync(Guid lotId, string slotCode, CancellationToken cancellationToken = default)
    {
        var normalized = slotCode.Trim().ToUpperInvariant();
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.ParkingLotId == lotId && x.SlotCode == normalized, cancellationToken);
    }

    public async Task<int> CountByCodeAsync(string slotCode, CancellationToken cancellationToken = default)
    {
        var normalized = slotCode.Trim().ToUpperInvariant();
        return await _context.ParkingSlots.CountAsync(x => x.SlotCode == normalized, cancellationToken);
    }

    public Task<int> CountByLotAsync(Guid lotId, CancellationToken cancellationToken = default) =>
        _context.ParkingSlots.CountAsync(x => x.ParkingLotId == lotId, cancellationToken);

    public Task<int> CountByFloorAsync(Guid floorId, CancellationToken cancellationToken = default) =>
        _context.ParkingSlots.CountAsync(x => x.FloorId == floorId, cancellationToken);

    public Task<int> CountByZoneAsync(Guid zoneId, CancellationToken cancellationToken = default) =>
        _context.ParkingSlots.CountAsync(x => x.ZoneId == zoneId, cancellationToken);

    /// <summary>
    /// Counts active effective penalty slots in a lot, optionally excluding one slot or treating one zone as non-penalty.
    /// </summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="excludeSlotId">Optional slot identifier to exclude.</param>
    /// <param name="unflaggedZoneId">Optional zone identifier to treat as non-penalty.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of matching effective penalty slots.</returns>
    public async Task<int> CountEffectivePenaltySlotsAsync(
        Guid lotId,
        Guid? excludeSlotId = null,
        Guid? unflaggedZoneId = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.ParkingSlots
            .AsNoTracking()
            .Where(s => s.ParkingLotId == lotId);

        if (excludeSlotId.HasValue)
        {
            var excludedId = excludeSlotId.Value;
            query = query.Where(s => s.Id != excludedId);
        }

        if (unflaggedZoneId.HasValue)
        {
            var unflaggedId = unflaggedZoneId.Value;
            return await query.CountAsync(
                s => s.IsPenaltySlot || (s.ZoneId != unflaggedId && s.Zone.IsPenaltyZone),
                cancellationToken);
        }

        return await query.CountAsync(
            s => s.IsPenaltySlot || s.Zone.IsPenaltyZone,
            cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountByZoneOfLotAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Where(x => x.ParkingLotId == lotId)
            .GroupBy(x => x.ZoneId)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ZoneId, x => x.Count, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetCodesIncludingDeletedAsync(Guid lotId, string codePrefix, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(x => x.ParkingLotId == lotId && x.SlotCode.StartsWith(codePrefix))
            .Select(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Ghi lại lịch sử thay đổi trạng thái của ô đỗ xe vào DbContext.</summary>
    public async Task AddStatusHistoryAsync(SlotStatusHistory history, CancellationToken cancellationToken = default)
    {
        await _context.SlotStatusHistories.AddAsync(history, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> HasStatusHistoryAsync(Guid slotId, string reason, CancellationToken cancellationToken = default) =>
        _context.SlotStatusHistories.AnyAsync(x => x.SlotId == slotId && x.ChangedReason == reason, cancellationToken);

    /// <summary>Cập nhật thông tin thực thể ô đỗ xe vào DbContext.</summary>
    public Task UpdateAsync(ParkingSlot slot, CancellationToken cancellationToken = default)
    {
        _context.ParkingSlots.Update(slot);
        return Task.CompletedTask;
    }

    /// <summary>Thêm mới một ô đỗ xe vào cơ sở dữ liệu.</summary>
    public async Task AddAsync(ParkingSlot slot, CancellationToken cancellationToken = default)
    {
        await _context.ParkingSlots.AddAsync(slot, cancellationToken);
    }

    /// <summary>Thêm hàng loạt ô đỗ xe vào cơ sở dữ liệu.</summary>
    public async Task AddRangeAsync(IEnumerable<ParkingSlot> slots, CancellationToken cancellationToken = default)
    {
        await _context.ParkingSlots.AddRangeAsync(slots, cancellationToken);
    }

    /// <summary>Trả về danh sách ParkingLotId trong <paramref name="lotIds"/> có chứa ô sạc EV (SlotType.EV).</summary>
    public async Task<IReadOnlySet<Guid>> GetLotIdsWithEvSlotsAsync(IReadOnlyCollection<Guid> lotIds, CancellationToken cancellationToken = default)
    {
        if (lotIds.Count == 0) return new HashSet<Guid>();

        var lotsWithEv = await _context.ParkingSlots
            .AsNoTracking()
            .Where(x => lotIds.Contains(x.ParkingLotId) && x.SlotType == SlotType.EV)
            .Select(x => x.ParkingLotId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return lotsWithEv.ToHashSet();
    }

    /// <summary>
    /// Retrieves tracked active slots in <see cref="SlotStatus.Reserved"/> whose hold expiration
    /// timestamp (<see cref="ParkingSlot.ReservedUntil"/>) has elapsed at or before <paramref name="nowUtc"/>.
    /// </summary>
    /// <param name="nowUtc">Reference UTC timestamp.</param>
    /// <param name="limit">Maximum number of slots to fetch per batch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Tracked expired reserved slots with floor and zone navigation properties loaded.</returns>
    public async Task<IReadOnlyList<ParkingSlot>> GetExpiredReservedSlotsAsync(
        DateTime nowUtc,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.Status == SlotStatus.Reserved &&
                        x.ReservedUntil != null &&
                        x.ReservedUntil <= nowUtc)
            .OrderBy(x => x.ReservedUntil)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Atomically acquires or extends a reservation hold in SQL when the slot is available, expired, already held by the
    /// same reservation, or uniquely matched by legacy owner user/plate metadata.
    /// </summary>
    /// <param name="slotId">Target slot identifier.</param>
    /// <param name="reservationId">Owning reservation or subscription identifier.</param>
    /// <param name="userId">Customer user identifier.</param>
    /// <param name="plateNumber">Vehicle plate number to record on the slot hold.</param>
    /// <param name="expectedLegacyPlate">Exact existing plate stored on a legacy hold without reservation ownership.</param>
    /// <param name="reservedUntilUtc">Hold expiration timestamp in UTC.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if one row was updated, <c>false</c> if blocked, or <c>null</c> when not relational.</returns>
    public async Task<bool?> TryAcquireOrExtendHoldSqlAsync(
        Guid slotId,
        Guid? reservationId,
        Guid userId,
        string? plateNumber,
        string? expectedLegacyPlate,
        DateTime reservedUntilUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsRelational())
        {
            return null;
        }

        var normalizedPlate = plateNumber?.Trim();
        var rows = await _context.ParkingSlots
            .Where(x => x.Id == slotId && x.IsActive &&
                (x.Status == SlotStatus.Available ||
                 (x.Status == SlotStatus.Reserved && x.ReservedUntil != null && x.ReservedUntil <= nowUtc) ||
                 (x.Status == SlotStatus.Reserved && reservationId != null && x.ReservedByReservationId == reservationId) ||
                 (x.Status == SlotStatus.Reserved && x.ReservedByReservationId == null && x.ReservedByUserId == userId &&
                  (expectedLegacyPlate == null || x.CurrentPlateNumber == expectedLegacyPlate))))
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, SlotStatus.Reserved)
                .SetProperty(p => p.ReservedByReservationId, reservationId)
                .SetProperty(p => p.ReservedByUserId, userId)
                .SetProperty(p => p.CurrentPlateNumber, normalizedPlate)
                .SetProperty(p => p.ReservedUntil, reservedUntilUtc)
                .SetProperty(p => p.LastStatusChangedAt, nowUtc),
                cancellationToken);

        DetachTrackedSlot(slotId);
        return rows == 1;
    }

    /// <summary>
    /// Atomically releases a reservation hold in SQL only while the slot remains in <see cref="SlotStatus.Reserved"/>
    /// and owned by <paramref name="reservationId"/> (or matching legacy hold plate).
    /// </summary>
    /// <param name="slotId">Target slot identifier.</param>
    /// <param name="reservationId">Reservation identifier requesting release, if known.</param>
    /// <param name="expectedLegacyPlate">Exact existing plate required when releasing a legacy hold without reservation ID.</param>
    /// <param name="targetStatus">Target status (e.g., Available or queued Safety Switch status).</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if one row was updated, <c>false</c> if ownership did not match, or <c>null</c> when not relational.</returns>
    public async Task<bool?> TryReleaseHoldSqlAsync(
        Guid slotId,
        Guid? reservationId,
        string? expectedLegacyPlate,
        SlotStatus targetStatus,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsRelational())
        {
            return null;
        }

        var rows = await _context.ParkingSlots
            .Where(x => x.Id == slotId && x.Status == SlotStatus.Reserved &&
                ((reservationId != null && x.ReservedByReservationId == reservationId) ||
                 (x.ReservedByReservationId == null &&
                  (expectedLegacyPlate == null || x.CurrentPlateNumber == expectedLegacyPlate))))
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, targetStatus)
                .SetProperty(p => p.PendingStatus, (SlotStatus?)null)
                .SetProperty(p => p.CurrentPlateNumber, (string?)null)
                .SetProperty(p => p.ReservedByUserId, (Guid?)null)
                .SetProperty(p => p.ReservedByReservationId, (Guid?)null)
                .SetProperty(p => p.ReservedUntil, (DateTime?)null)
                .SetProperty(p => p.LastStatusChangedAt, nowUtc),
                cancellationToken);

        DetachTrackedSlot(slotId);
        return rows == 1;
    }

    /// <summary>
    /// Atomically releases an expired hold in SQL only when owner reservation and expiration timestamp match the scan snapshot.
    /// </summary>
    /// <param name="slotId">Target slot identifier.</param>
    /// <param name="expectedReservationId">Expected reservation owner at scan time (may be null for legacy holds).</param>
    /// <param name="expectedReservedUntilUtc">Expected hold expiration timestamp observed at scan time.</param>
    /// <param name="nowUtc">Cutoff UTC timestamp.</param>
    /// <param name="targetStatus">Target status (Available or queued Safety Switch status).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if one row was updated, <c>false</c> if concurrently renewed, or <c>null</c> when not relational.</returns>
    public async Task<bool?> TryReleaseExpiredHoldSqlAsync(
        Guid slotId,
        Guid? expectedReservationId,
        DateTime expectedReservedUntilUtc,
        DateTime nowUtc,
        SlotStatus targetStatus,
        CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsRelational())
        {
            return null;
        }

        var rows = await _context.ParkingSlots
            .Where(x => x.Id == slotId &&
                        x.Status == SlotStatus.Reserved &&
                        x.ReservedByReservationId == expectedReservationId &&
                        x.ReservedUntil == expectedReservedUntilUtc &&
                        x.ReservedUntil <= nowUtc)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, targetStatus)
                .SetProperty(p => p.PendingStatus, (SlotStatus?)null)
                .SetProperty(p => p.CurrentPlateNumber, (string?)null)
                .SetProperty(p => p.ReservedByUserId, (Guid?)null)
                .SetProperty(p => p.ReservedByReservationId, (Guid?)null)
                .SetProperty(p => p.ReservedUntil, (DateTime?)null)
                .SetProperty(p => p.LastStatusChangedAt, nowUtc),
                cancellationToken);

        DetachTrackedSlot(slotId);
        return rows == 1;
    }

    /// <summary>
    /// Detaches any tracked <see cref="ParkingSlot"/> instance after an out-of-band <c>ExecuteUpdateAsync</c>
    /// so subsequent <c>SaveChangesAsync</c> calls will not encounter stale <c>RowVersion</c> tokens.
    /// </summary>
    /// <param name="slotId">Identifier of the updated slot.</param>
    private void DetachTrackedSlot(Guid slotId)
    {
        var entry = _context.ChangeTracker.Entries<ParkingSlot>()
            .FirstOrDefault(e => e.Entity.Id == slotId);
        if (entry != null)
        {
            entry.State = EntityState.Detached;
        }
    }
}
