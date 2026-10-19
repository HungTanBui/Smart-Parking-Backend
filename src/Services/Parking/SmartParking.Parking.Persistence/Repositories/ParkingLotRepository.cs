using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

public class ParkingLotRepository : IParkingLotRepository
{
    private readonly ParkingDbContext _context;

    public ParkingLotRepository(ParkingDbContext context)
    {
        _context = context;
    }

    public async Task<ParkingLot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .Include(x => x.Floors)
            .Include(x => x.Zones)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<ParkingLot?> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .Include(x => x.Floors)
            .Include(x => x.Zones)
            .FirstOrDefaultAsync(x => x.Code == code, cancellationToken);
    }

    public async Task<IEnumerable<ParkingLot>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        // Oldest first: facility-info uses the first lot, which must stay the seeded 3D lot
        return await _context.ParkingLots
            .AsNoTracking()
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<ParkingLot?> GetFullFacilityDetailsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingLots
            .Include(x => x.Floors.OrderBy(f => f.FloorNumber))
                .ThenInclude(f => f.Zones.OrderBy(z => z.ZoneCode))
            .Include(x => x.Floors)
                .ThenInclude(f => f.Slots.OrderBy(s => s.SlotCode))
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task AddAsync(ParkingLot lot, CancellationToken cancellationToken = default)
    {
        await _context.ParkingLots.AddAsync(lot, cancellationToken);
    }
}
