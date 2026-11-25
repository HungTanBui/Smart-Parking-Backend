using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

/// <summary>EF Core repository for <see cref="ShiftReplacementLog"/>.</summary>
public class ShiftReplacementLogRepository : IShiftReplacementLogRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes a shift replacement log repository.</summary>
    /// <param name="context">The workforce database context.</param>
    public ShiftReplacementLogRepository(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task AddAsync(ShiftReplacementLog log, CancellationToken ct = default)
    {
        await _context.ShiftReplacementLogs.AddAsync(log, ct);
    }
}
