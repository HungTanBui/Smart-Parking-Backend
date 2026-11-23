using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

/// <summary>EF Core repository for <see cref="ShiftVacancy"/>.</summary>
public class ShiftVacancyRepository : IShiftVacancyRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes a shift vacancy repository.</summary>
    /// <param name="context">The workforce database context.</param>
    public ShiftVacancyRepository(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task<ShiftVacancy?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _context.ShiftVacancies.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShiftVacancy>> GetOpenByLotAndDateRangeAsync(
        Guid parkingLotId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default) =>
        await _context.ShiftVacancies
            .Where(x => x.ParkingLotId == parkingLotId && x.Status == VacancyStatus.Open && x.WorkDate >= from && x.WorkDate <= to)
            .OrderBy(x => x.StartsAt)
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task AddAsync(ShiftVacancy vacancy, CancellationToken ct = default)
    {
        await _context.ShiftVacancies.AddAsync(vacancy, ct);
    }

    /// <inheritdoc />
    public async Task AddRangeAsync(IReadOnlyCollection<ShiftVacancy> vacancies, CancellationToken ct = default)
    {
        await _context.ShiftVacancies.AddRangeAsync(vacancies, ct);
    }
}
