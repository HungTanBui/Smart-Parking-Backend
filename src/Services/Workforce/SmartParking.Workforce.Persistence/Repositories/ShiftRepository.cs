using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

public class ShiftRepository : IShiftRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes a shift repository.</summary>
    /// <param name="context">The parking database context.</param>
    public ShiftRepository(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task<Shift?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _context.Shifts.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Shift>> GetByLotAsync(Guid parkingLotId, bool includeInactive = false, CancellationToken ct = default)
    {
        var query = _context.Shifts.Where(x => x.ParkingLotId == parkingLotId);
        if (!includeInactive)
        {
            query = query.Where(x => x.IsActive);
        }

        return await query.OrderBy(x => x.StartTime).ThenBy(x => x.Name).ToListAsync(ct);
    }

    /// <inheritdoc />
    public Task<bool> ActiveNameExistsAsync(Guid parkingLotId, string name, Guid? excludeShiftId = null, CancellationToken ct = default)
    {
        var trimmedName = name.Trim();
        return _context.Shifts.AnyAsync(
            x => x.ParkingLotId == parkingLotId && x.IsActive && x.Name == trimmedName &&
                 (!excludeShiftId.HasValue || x.Id != excludeShiftId.Value),
            ct);
    }

    /// <inheritdoc />
    public async Task AddAsync(Shift shift, CancellationToken ct = default)
    {
        await _context.Shifts.AddAsync(shift, ct);
    }
}
