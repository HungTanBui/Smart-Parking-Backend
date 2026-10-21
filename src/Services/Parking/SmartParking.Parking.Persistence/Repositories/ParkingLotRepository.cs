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
    private readonly ParkingDbContext _context;

    public ParkingLotRepository(ParkingDbContext context)
    {
        _context = context;
    }

    /// <summary>Lấy thông tin bãi đỗ xe theo Id kèm danh sách tầng và khu vực.</summary>
    public async Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .Include(x => x.Floors)
            .Include(x => x.Zones)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <summary>Lấy thông tin bãi đỗ xe theo mã định danh duy nhất (Code).</summary>
    public async Task<ParkingLot?> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .Include(x => x.Floors)
            .Include(x => x.Zones)
            .FirstOrDefaultAsync(x => x.Code == code, cancellationToken);
    }

    /// <summary>Lấy danh sách tất cả các bãi đỗ xe trong hệ thống.</summary>
    public async Task<IEnumerable<ParkingLot>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    /// <summary>Lấy toàn bộ chi tiết cơ sở hạ tầng (tầng, khu vực, danh sách ô đỗ) của bãi xe.</summary>
    public async Task<ParkingLot?> GetFullFacilityDetailsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .Include(x => x.Floors.OrderBy(f => f.FloorNumber))
                .ThenInclude(f => f.Zones.OrderBy(z => z.ZoneCode))
            .Include(x => x.Floors)
                .ThenInclude(f => f.Slots.OrderBy(s => s.SlotCode))
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <summary>Thêm một bãi đỗ xe mới vào cơ sở dữ liệu.</summary>
    public async Task AddAsync(ParkingLot lot, CancellationToken cancellationToken = default)
    {
        await _context.ParkingLots.AddAsync(lot, cancellationToken);
    }
}
