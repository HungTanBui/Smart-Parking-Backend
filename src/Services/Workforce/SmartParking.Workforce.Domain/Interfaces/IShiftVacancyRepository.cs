using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Interfaces;

/// <summary>Storage for open and closed shift vacancies.</summary>
public interface IShiftVacancyRepository
{
    /// <summary>Gets a shift vacancy by identifier.</summary>
    /// <param name="id">The vacancy identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The vacancy when found; otherwise null.</returns>
    Task<ShiftVacancy?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Gets open vacancies of a parking lot whose work dates fall in the inclusive range.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="from">The first work date.</param>
    /// <param name="to">The last work date.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The open vacancies ordered by start time.</returns>
    Task<IReadOnlyList<ShiftVacancy>> GetOpenByLotAndDateRangeAsync(
        Guid parkingLotId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default);

    /// <summary>Adds a vacancy to the current unit of work.</summary>
    /// <param name="vacancy">The vacancy to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(ShiftVacancy vacancy, CancellationToken ct = default);

    /// <summary>Adds vacancies to the current unit of work.</summary>
    /// <param name="vacancies">The vacancies to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddRangeAsync(IReadOnlyCollection<ShiftVacancy> vacancies, CancellationToken ct = default);
}
