using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

/// <summary>
/// Triển khai truy xuất và thao tác dữ liệu bãi đỗ xe qua Entity Framework Core.
/// </summary>
public class ParkingLotRepository : IParkingLotRepository
{
    /// <summary>
    /// Case- and accent-insensitive collation used for search. Unlike Vietnamese_CI_AI it also treats
    /// "Đ" as "D", so "da nang" finds "Đà Nẵng".
    /// </summary>
    public const string AccentInsensitiveCollation = "Latin1_General_100_CI_AI";

    private readonly ParkingDbContext _context;

    public ParkingLotRepository(ParkingDbContext context)
    {
        _context = context;
    }

    /// <summary>Lấy thông tin bãi đỗ xe theo Id kèm danh sách tầng và khu vực.</summary>
    public async Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .AsSplitQuery()
            .Include(x => x.Floors)
            .Include(x => x.Zones)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <summary>Lấy thông tin bãi đỗ xe theo mã định danh duy nhất (Code).</summary>
    public async Task<ParkingLot?> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .AsSplitQuery()
            .Include(x => x.Floors)
            .Include(x => x.Zones)
            .FirstOrDefaultAsync(x => x.Code == code, cancellationToken);
    }

    /// <summary>Lấy danh sách tất cả các bãi đỗ xe trong hệ thống.</summary>
    public async Task<IEnumerable<ParkingLot>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        // Oldest first: facility-info uses the first lot, which must stay the seeded 3D lot
        return await _context.ParkingLots
            .AsNoTracking()
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lấy toàn bộ chi tiết cơ sở hạ tầng (tầng, khu vực, danh sách ô đỗ) của bãi xe.</summary>
    public async Task<ParkingLot?> GetFullFacilityDetailsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.Floors.OrderBy(f => f.FloorNumber))
                .ThenInclude(f => f.Zones.OrderBy(z => z.ZoneCode))
            .Include(x => x.Floors)
                .ThenInclude(f => f.Slots.OrderBy(s => s.SlotCode))
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <summary>Loads a read-only parking lot and its floors for a facility summary.</summary>
    /// <param name="lotIdOrCode">Trimmed lot ID or code, or null or empty for the oldest active lot.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>The matching lot with its floors, or null if no lot matches.</returns>
    public async Task<ParkingLot?> GetFacilitySummaryAsync(string? lotIdOrCode, CancellationToken cancellationToken = default)
    {
        var query = _context.ParkingLots
            .AsNoTracking()
            .Include(x => x.Floors);

        if (string.IsNullOrWhiteSpace(lotIdOrCode))
        {
            return await query
                .Where(x => x.IsActive)
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (Guid.TryParse(lotIdOrCode, out var lotGuid))
        {
            var byId = await query.FirstOrDefaultAsync(x => x.Id == lotGuid, cancellationToken);
            if (byId != null)
            {
                return byId;
            }
        }

        return await query.FirstOrDefaultAsync(x => x.Code == lotIdOrCode, cancellationToken);
    }

    /// <summary>
    /// Loads read-only active parking lots and their floors matching the requested IDs or codes in a single query.
    /// </summary>
    /// <param name="lotIdsOrCodes">Trimmed lot IDs or codes; empty returns all active lots ordered oldest first.</param>
    /// <param name="cancellationToken">Cancellation token for the query.</param>
    /// <returns>Matching active <see cref="ParkingLot"/> entities with floors included.</returns>
    public async Task<IReadOnlyList<ParkingLot>> GetFacilitySummariesAsync(
        IReadOnlyCollection<string> lotIdsOrCodes,
        CancellationToken cancellationToken = default)
    {
        var query = _context.ParkingLots
            .AsNoTracking()
            .Include(x => x.Floors)
            .Where(x => x.IsActive);

        if (lotIdsOrCodes.Count == 0)
        {
            return await query
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        var guidIds = new List<Guid>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in lotIdsOrCodes)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var trimmed = raw.Trim();
            if (Guid.TryParse(trimmed, out var guid))
            {
                guidIds.Add(guid);
            }
            codes.Add(trimmed);
        }

        if (guidIds.Count == 0 && codes.Count == 0)
        {
            return Array.Empty<ParkingLot>();
        }

        return await query
            .Where(x => guidIds.Contains(x.Id) || codes.Contains(x.Code))
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Thêm một bãi đỗ xe mới vào cơ sở dữ liệu.</summary>
    public async Task AddAsync(ParkingLot lot, CancellationToken cancellationToken = default)
    {
        await _context.ParkingLots.AddAsync(lot, cancellationToken);
    }

    public async Task<ParkingLot?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<ParkingLot?> GetSummaryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots.AnyAsync(x => x.Code == code, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetCodesWithPrefixAsync(string baseCode, CancellationToken cancellationToken = default)
    {
        var prefix = baseCode + "-";
        return await _context.ParkingLots
            .AsNoTracking()
            .Where(x => x.Code == baseCode || x.Code.StartsWith(prefix))
            .Select(x => x.Code)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ActiveNameAddressExistsAsync(string name, string address, Guid? excludeLotId, CancellationToken cancellationToken = default)
    {
        // Column collation is case-insensitive; inputs are already trimmed with single spaces
        return await _context.ParkingLots.AnyAsync(
            x => x.IsActive
                 && x.Name == name
                 && x.Address == address
                 && (excludeLotId == null || x.Id != excludeLotId),
            cancellationToken);
    }

    public Task<bool> IsManagedByAsync(Guid lotId, Guid managerId, CancellationToken cancellationToken = default) =>
        _context.ParkingLots.AnyAsync(x => x.Id == lotId && x.ManagerId == managerId, cancellationToken);

    public async Task<(IReadOnlyList<ParkingLot> Items, int TotalCount)> SearchAsync(
        ParkingLotSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        var query = _context.ParkingLots.AsNoTracking();

        if (!criteria.IncludeInactive)
        {
            query = query.Where(x => x.IsActive);
        }

        if (criteria.ManagerId.HasValue)
        {
            query = query.Where(x => x.ManagerId == criteria.ManagerId.Value);
        }

        if (criteria.Status.HasValue)
        {
            query = query.Where(x => x.Status == criteria.Status.Value);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var term = criteria.Search.Trim();
            query = query.Where(x =>
                EF.Functions.Collate(x.Name, AccentInsensitiveCollation).Contains(term) ||
                EF.Functions.Collate(x.Address, AccentInsensitiveCollation).Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<IReadOnlyList<ParkingLot>> SearchMatchingAsync(
        ParkingLotSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        var query = _context.ParkingLots.AsNoTracking();

        if (!criteria.IncludeInactive)
        {
            query = query.Where(x => x.IsActive);
        }

        if (criteria.ManagerId.HasValue)
        {
            query = query.Where(x => x.ManagerId == criteria.ManagerId.Value);
        }

        if (criteria.Status.HasValue)
        {
            query = query.Where(x => x.Status == criteria.Status.Value);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var term = criteria.Search.Trim();
            query = query.Where(x =>
                EF.Functions.Collate(x.Name, AccentInsensitiveCollation).Contains(term) ||
                EF.Functions.Collate(x.Address, AccentInsensitiveCollation).Contains(term));
        }

        return await query.ToListAsync(cancellationToken);
    }
}
