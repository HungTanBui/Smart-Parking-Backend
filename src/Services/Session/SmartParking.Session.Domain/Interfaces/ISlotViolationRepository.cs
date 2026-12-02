using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;

namespace SmartParking.Session.Domain.Interfaces;

/// <summary>Repository contract for <see cref="SlotViolationRecord"/> entities.</summary>
public interface ISlotViolationRepository
{
    /// <summary>Gets a violation record by its unique identifier, including its owning session.</summary>
    /// <param name="id">Violation identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching <see cref="SlotViolationRecord"/> or <c>null</c>.</returns>
    Task<SlotViolationRecord?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Checks whether an active session already has an open pending relocation.</summary>
    /// <param name="sessionId">Parking session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if a <see cref="ViolationRelocationStatus.PendingRelocation"/> record exists.</returns>
    Task<bool> HasPendingRelocationForSessionAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Lists violation records for a parking lot, optionally filtered by relocation status.</summary>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered list of violation records (newest first).</returns>
    Task<IReadOnlyList<SlotViolationRecord>> ListByLotAsync(
        Guid parkingLotId,
        ViolationRelocationStatus? status = null,
        CancellationToken cancellationToken = default);

    /// <summary>Lists violation records for a specific parking session.</summary>
    /// <param name="sessionId">Parking session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered list of violation records for the session.</returns>
    Task<IReadOnlyList<SlotViolationRecord>> ListBySessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>Adds a new violation record to the repository.</summary>
    /// <param name="record">The record to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddAsync(SlotViolationRecord record, CancellationToken cancellationToken = default);

    /// <summary>Marks an existing violation record as modified.</summary>
    /// <param name="record">The record to update.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task UpdateAsync(SlotViolationRecord record, CancellationToken cancellationToken = default);
}
