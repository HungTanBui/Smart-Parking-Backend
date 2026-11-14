using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Interfaces;

public interface IShiftRepository
{
    /// <summary>Gets a shift by identifier.</summary>
    /// <param name="id">The shift identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The shift when found; otherwise null.</returns>
    Task<Shift?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Gets shifts belonging to a parking lot.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="includeInactive">Whether inactive shifts are included.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The ordered shifts.</returns>
    Task<IReadOnlyList<Shift>> GetByLotAsync(Guid parkingLotId, bool includeInactive = false, CancellationToken ct = default);

    /// <summary>Determines whether an active shift name is already used in a lot.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="name">The normalized candidate name.</param>
    /// <param name="excludeShiftId">An optional shift identifier to exclude.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True when the active name exists.</returns>
    Task<bool> ActiveNameExistsAsync(Guid parkingLotId, string name, Guid? excludeShiftId = null, CancellationToken ct = default);

    /// <summary>Adds a shift to the current unit of work.</summary>
    /// <param name="shift">The shift to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(Shift shift, CancellationToken ct = default);
}
