using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Interfaces;

public interface ILotPositionRepository
{
    /// <summary>Gets a position by identifier.</summary>
    /// <param name="id">The position identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The position when found; otherwise null.</returns>
    Task<LotPosition?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Gets the positions of a parking lot ordered for display.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="includeInactive">Whether deactivated positions are included.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The ordered positions.</returns>
    Task<IReadOnlyList<LotPosition>> GetByLotAsync(Guid parkingLotId, bool includeInactive = false, CancellationToken ct = default);

    /// <summary>Determines whether a position name is already used in a lot (active or not).</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="name">The candidate name.</param>
    /// <param name="excludePositionId">An optional position identifier to exclude.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True when the name exists.</returns>
    Task<bool> NameExistsAsync(Guid parkingLotId, string name, Guid? excludePositionId = null, CancellationToken ct = default);

    /// <summary>Adds a position to the current unit of work.</summary>
    /// <param name="position">The position to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(LotPosition position, CancellationToken ct = default);
}
