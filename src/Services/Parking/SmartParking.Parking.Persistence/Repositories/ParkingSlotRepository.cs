using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

public class ParkingSlotRepository : IParkingSlotRepository
{
    private readonly ParkingDbContext _context;

    public ParkingSlotRepository(ParkingDbContext context)
    {
        _context = context;
    }

    public async Task<ParkingSlot?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<ParkingSlot?> GetByCodeAsync(string slotCode, CancellationToken cancellationToken = default)
    {
        var normalized = slotCode.Trim().ToUpperInvariant();
        return await _context.ParkingSlots
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.SlotCode == normalized, cancellationToken);
    }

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

    public async Task<IEnumerable<ParkingSlot>> GetSlotsByFloorNumberAsync(int floorNumber, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .Where(x => x.Floor != null && x.Floor.FloorNumber == floorNumber)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<IEnumerable<ParkingSlot>> GetAllSlotsAsync(CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Include(x => x.Floor)
            .Include(x => x.Zone)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<IEnumerable<ParkingSlot>> GetSlotsByLotAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .Where(x => x.ParkingLotId == lotId)
            .OrderBy(x => x.SlotCode)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetCountByStatusAsync(Guid lotId, SlotStatus status, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSlots
            .AsNoTracking()
            .CountAsync(x => x.ParkingLotId == lotId && x.Status == status, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, LotSlotCounts>> GetStatusCountsByLotsAsync(
        IReadOnlyCollection<Guid> lotIds, CancellationToken cancellationToken = default)
    {
        if (lotIds.Count == 0)
        {
            return new Dictionary<Guid, LotSlotCounts>();
        }

        var rows = await _context.ParkingSlots
            .AsNoTracking()
            .Where(x => lotIds.Contains(x.ParkingLotId))
            .GroupBy(x => new { x.ParkingLotId, x.Status })
            .Select(g => new { g.Key.ParkingLotId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);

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
                        Maintenance: Count(SlotStatus.Maintenance));
                });
    }

    public Task UpdateAsync(ParkingSlot slot, CancellationToken cancellationToken = default)
    {
        _context.ParkingSlots.Update(slot);
        return Task.CompletedTask;
    }

    public async Task AddAsync(ParkingSlot slot, CancellationToken cancellationToken = default)
    {
        await _context.ParkingSlots.AddAsync(slot, cancellationToken);
    }

    public async Task AddRangeAsync(IEnumerable<ParkingSlot> slots, CancellationToken cancellationToken = default)
    {
        await _context.ParkingSlots.AddRangeAsync(slots, cancellationToken);
    }
}
