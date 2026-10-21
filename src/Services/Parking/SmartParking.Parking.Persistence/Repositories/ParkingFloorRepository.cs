using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

public class ParkingFloorRepository : IParkingFloorRepository
{
    private readonly ParkingDbContext _context;

    public ParkingFloorRepository(ParkingDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<ParkingFloor>> GetByLotAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingFloors
            .AsNoTracking()
            .Where(x => x.ParkingLotId == lotId)
            .OrderBy(x => x.FloorNumber)
            .ToListAsync(cancellationToken);
    }

    public async Task<ParkingFloor?> GetAsync(Guid lotId, Guid floorId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingFloors
            .FirstOrDefaultAsync(x => x.ParkingLotId == lotId && x.Id == floorId, cancellationToken);
    }

    public async Task<bool> FloorNumberExistsAsync(Guid lotId, int floorNumber, Guid? excludeFloorId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingFloors.AnyAsync(
            x => x.ParkingLotId == lotId && x.FloorNumber == floorNumber && (excludeFloorId == null || x.Id != excludeFloorId),
            cancellationToken);
    }

    public Task<int> CountByLotAsync(Guid lotId, CancellationToken cancellationToken = default) =>
        _context.ParkingFloors.CountAsync(x => x.ParkingLotId == lotId, cancellationToken);

    public async Task AddAsync(ParkingFloor floor, CancellationToken cancellationToken = default)
    {
        await _context.ParkingFloors.AddAsync(floor, cancellationToken);
    }
}
