using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence.Repositories;

public class LotPositionRepository : ILotPositionRepository
{
    private readonly ParkingDbContext _context;

    /// <summary>Initializes a lot-position repository.</summary>
    /// <param name="context">The parking database context.</param>
    public LotPositionRepository(ParkingDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task<LotPosition?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _context.LotPositions.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<LotPosition>> GetByLotAsync(Guid parkingLotId, bool includeInactive = false, CancellationToken ct = default)
    {
        var query = _context.LotPositions.Where(x => x.ParkingLotId == parkingLotId);
        if (!includeInactive)
        {
            query = query.Where(x => x.IsActive);
        }

        return await query.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync(ct);
    }

    /// <inheritdoc />
    public Task<bool> NameExistsAsync(Guid parkingLotId, string name, Guid? excludePositionId = null, CancellationToken ct = default)
    {
        var trimmedName = name.Trim();
        return _context.LotPositions.AnyAsync(
            x => x.ParkingLotId == parkingLotId && x.Name == trimmedName &&
                 (!excludePositionId.HasValue || x.Id != excludePositionId.Value),
            ct);
    }

    /// <inheritdoc />
    public async Task AddAsync(LotPosition position, CancellationToken ct = default)
    {
        await _context.LotPositions.AddAsync(position, ct);
    }
}
