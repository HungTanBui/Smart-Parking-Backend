using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>Parking policy versions and the customers' acceptances of them.</summary>
public interface IParkingPolicyRepository
{
    /// <summary>
    /// The draft or the published version of a lot (tracked, so a command can change it).
    /// </summary>
    /// <param name="parkingLotId">Lot; null = SPACEIN default policy.</param>
    /// <param name="status"><see cref="ParkingPolicyStatus.Draft"/> or <see cref="ParkingPolicyStatus.Published"/> (at most one row each).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The version, or null when there is none.</returns>
    Task<ParkingPolicyVersion?> GetByStatusAsync(Guid? parkingLotId, ParkingPolicyStatus status, CancellationToken cancellationToken = default);

    /// <summary>
    /// Highest version number the lot has published (superseded versions included, the draft excluded).
    /// </summary>
    /// <param name="parkingLotId">Lot; null = SPACEIN default policy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The highest number, 0 when the lot has never published a version.</returns>
    Task<int> GetLatestPublishedVersionNumberAsync(Guid? parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>Most history entries returned by <see cref="GetPublishedHistoryAsync"/> (the newest ones).</summary>
    const int MaxHistoryEntries = 100;

    /// <summary>
    /// The lot's own versions that were ever published (Published and Superseded, never the draft nor the SPACEIN
    /// default), newest first, at most <see cref="MaxHistoryEntries"/>, each with its clause and acceptance counts
    /// (read-only, one SQL statement, clause text not loaded).
    /// </summary>
    /// <param name="parkingLotId">Lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newest versions, empty when the lot has never published one.</returns>
    Task<IReadOnlyList<PolicyHistoryEntry>> GetPublishedHistoryAsync(Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// One of the lot's own published or superseded versions with its acceptance count (read-only).
    /// </summary>
    /// <param name="parkingLotId">Lot the version must belong to.</param>
    /// <param name="policyVersionId">Version id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The version, or null when it does not exist, belongs to another lot or the default, or is a draft.</returns>
    Task<PolicyVersionWithAcceptances?> GetPublishedVersionAsync(Guid parkingLotId, Guid policyVersionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new version (saved by the unit of work).
    /// </summary>
    /// <param name="version">The version to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the version is tracked.</returns>
    Task AddVersionAsync(ParkingPolicyVersion version, CancellationToken cancellationToken = default);

    /// <summary>
    /// Publishes the lot's draft in one transaction: the current published version is superseded and saved first,
    /// then the draft is published and saved, so the one-published-per-lot index never sees two rows.
    /// Saves on its own (not through the unit of work).
    /// </summary>
    /// <param name="parkingLotId">Lot.</param>
    /// <param name="publishedBy">Manager or admin who publishes.</param>
    /// <param name="nowUtc">Current UTC time.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>False when the lot has no draft (nothing changed); true when the draft is now in force.</returns>
    Task<bool> PublishDraftAsync(Guid parkingLotId, Guid publishedBy, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a draft that was never published (saved by the unit of work).
    /// </summary>
    /// <param name="draft">The draft to remove.</param>
    void RemoveDraft(ParkingPolicyVersion draft);

    /// <summary>
    /// The user's acceptance of a version.
    /// </summary>
    /// <param name="userId">Customer.</param>
    /// <param name="policyVersionId">Version.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The acceptance, or null when the user has not accepted the version.</returns>
    Task<ParkingPolicyAcceptance?> GetAcceptanceAsync(Guid userId, Guid policyVersionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds an acceptance (saved by the unit of work).
    /// </summary>
    /// <param name="acceptance">The acceptance to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the acceptance is tracked.</returns>
    Task AddAcceptanceAsync(ParkingPolicyAcceptance acceptance, CancellationToken cancellationToken = default);
}
