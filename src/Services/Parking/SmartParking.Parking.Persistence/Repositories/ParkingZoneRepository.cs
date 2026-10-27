using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

public class ParkingZoneRepository : IParkingZoneRepository
{
    private readonly ParkingDbContext _context;

    public ParkingZoneRepository(ParkingDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<ParkingZone>> GetByFloorAsync(Guid floorId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingZones
            .Include(x => x.Floor)
            .Where(x => x.FloorId == floorId)
            .OrderBy(x => x.ZoneCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ParkingZone>> GetByLotAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingZones
            .AsNoTracking()
            .Where(x => x.ParkingLotId == lotId)
            .OrderBy(x => x.ZoneCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<ParkingZone?> GetAsync(Guid lotId, Guid zoneId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingZones
            .Include(x => x.Floor)
            .FirstOrDefaultAsync(x => x.ParkingLotId == lotId && x.Id == zoneId, cancellationToken);
    }

    public async Task<bool> ZoneCodeExistsAsync(Guid lotId, string zoneCode, CancellationToken cancellationToken = default)
    {
        var normalized = zoneCode.Trim().ToUpperInvariant();
        return await _context.ParkingZones.AnyAsync(x => x.ParkingLotId == lotId && x.ZoneCode == normalized, cancellationToken);
    }

    public async Task AddAsync(ParkingZone zone, CancellationToken cancellationToken = default)
    {
        await _context.ParkingZones.AddAsync(zone, cancellationToken);
    }
}
