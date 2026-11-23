using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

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
    /// Computes aggregated slot status counts grouped by parking lot ID, adjusting for floor maintenance and expired holds.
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
                IsExpiredHold = x.Status == SlotStatus.Reserved && x.ReservedUntil != null && x.ReservedUntil <= nowUtc
            })
            .Select(g => new { g.Key.ParkingLotId, g.Key.Status, g.Key.FloorStatus, g.Key.IsExpiredHold, Count = g.Count() })
            .ToListAsync(cancellationToken);

        // Free slots of a floor under maintenance count as Maintenance (same status as the maps show);
        // expired holds revert to Available so lot cards stay accurate.
        var rows = grouped.Select(r => new
        {
            r.ParkingLotId,
            Status = ParkingSlot.EffectiveStatus(r.Status, r.FloorStatus, r.IsExpiredHold ? nowUtc : null, nowUtc),
            r.Count
        });

        return rows
            .GroupBy(r => r.ParkingLotId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    int Count(SlotStatus status) => g.Where(r => r.Status == status).Sum(r => r.Count);
                    return new LotSlotCounts(
                        Total: g.Sum(r => r.Count),
                        Available: Count(SlotStatus.Available),
                        Reserved: Count(SlotStatus.Reserved),
                        Occupied: Count(SlotStatus.Occupied),
                        Maintenance: Count(SlotStatus.Maintenance),
                        Unavailable: Count(SlotStatus.Unavailable));
                });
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
        var slotIds = await _context.ParkingSlots.IgnoreQueryFilters()
            .Where(s => s.ParkingLotId == lotId)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        if (slotIds.Count == 0)
        {
            return Array.Empty<SlotStatusHistory>();
        }

        return await _context.SlotStatusHistories
            .AsNoTracking()
            .Where(h => h.ChangedAt >= fromUtc && h.ChangedAt < toUtc && slotIds.Contains(h.SlotId))
            .OrderBy(h => h.ChangedAt)
            .ThenBy(h => h.Id)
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
}
