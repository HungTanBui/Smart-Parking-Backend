using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Interfaces;

/// <summary>Storage for shift replacement audit logs.</summary>
public interface IShiftReplacementLogRepository
{
    /// <summary>Adds a shift replacement log entry to the current unit of work.</summary>
    /// <param name="log">The replacement log entry.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(ShiftReplacementLog log, CancellationToken ct = default);
}
