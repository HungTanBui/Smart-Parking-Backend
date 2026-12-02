using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Domain.Interfaces;

/// <summary>
/// Minimal parking session metadata returned for payment revenue attribution and dashboard display.
/// </summary>
/// <param name="Id">Session identifier.</param>
/// <param name="LicensePlate">Exit license plate when recorded, otherwise entry license plate.</param>
/// <param name="VehicleType">Vehicle category (e.g. Car).</param>
/// <param name="BodyType">Optional vehicle body or engine type.</param>
/// <param name="EntryAutoAccepted">True if recognized automatically at entry; false when manually entered by staff.</param>
/// <param name="HasReservation">True if the session was linked to a prepaid reservation.</param>
public sealed record LotSessionReferenceMetadata(
    Guid Id,
    string LicensePlate,
    string VehicleType,
    string? BodyType,
    bool EntryAutoAccepted,
    bool HasReservation);

public interface IParkingSessionRepository
{
    /// <summary>Checks an exact slot identifier within one lot.</summary>
    /// <param name="parkingLotId">Lot owning the slot.</param>
    /// <param name="slotCode">Canonical code or slot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the slot has an active session.</returns>
    Task<bool> HasActiveSessionOnSlotAsync(Guid parkingLotId, string slotCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a parking session by its unique identifier.
    /// </summary>
    /// <param name="id">The parking session ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The parking session entity if found, otherwise null.</returns>
    Task<ParkingSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves an active parking session by normalized license plate and optional lot filter.
    /// </summary>
    /// <param name="normalizedPlate">The license plate without spaces and special symbols.</param>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active parking session if found, otherwise null.</returns>
    Task<ParkingSession?> GetActiveByNormalizedPlateAsync(string normalizedPlate, Guid? parkingLotId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves active session reservation IDs keyed by normalized entry plate for a batch of license plates in a single query.
    /// </summary>
    /// <param name="normalizedPlates">Distinct normalized license plates to look up.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Dictionary mapping each active normalized plate to its linked reservation ID (or null for walk-ins).</returns>
    Task<IReadOnlyDictionary<string, Guid?>> GetActiveReservationIdsByNormalizedPlatesAsync(
        IReadOnlyCollection<string> normalizedPlates,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, Guid?>>(new Dictionary<string, Guid?>());

    /// <summary>
    /// Retrieves an active parking session by assigned slot code.
    /// </summary>
    /// <param name="slotCode">The slot code string.</param>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active parking session occupying the slot if found, otherwise null.</returns>
    Task<ParkingSession?> GetActiveBySlotCodeAsync(string slotCode, Guid? parkingLotId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the active session of a walk-in ticket number: the whole session code, or only its last six characters
    /// when exactly one active session of the lot ends with them.
    /// </summary>
    /// <param name="ticketNumber">The ticket number cleaned by SessionTicketNumber.Normalize.</param>
    /// <param name="parkingLotId">Optional parking lot ID to search in.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active session, or null when none (or several, for the short form) match.</returns>
    Task<ParkingSession?> GetActiveByTicketNumberAsync(string ticketNumber, Guid? parkingLotId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all parking sessions associated with a specific owner user.
    /// </summary>
    /// <param name="ownerUserId">The customer user ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of the user's parking sessions.</returns>
    Task<IReadOnlyList<ParkingSession>> GetByOwnerUserIdAsync(Guid ownerUserId, CancellationToken cancellationToken = default);

    /// <summary>Gets only active sessions owned by one user.</summary>
    /// <param name="ownerUserId">Authenticated vehicle owner.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Open parking sessions sorted by entry time.</returns>
    Task<IReadOnlyList<ParkingSession>> GetActiveByOwnerUserIdAsync(Guid ownerUserId, CancellationToken cancellationToken = default);

    /// <summary>Gets the signed-in owner's completed stays for a single plate.</summary>
    /// <param name="ownerId">Authenticated vehicle owner.</param>
    /// <param name="plate">Normalized entry license plate.</param>
    /// <param name="offset">Number of completed sessions to skip.</param>
    /// <param name="limit">Maximum number of sessions to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completed sessions in reverse entry order.</returns>
    Task<IReadOnlyList<ParkingSession>> GetCompletedByOwnerAndPlateAsync(
        Guid ownerId, string plate, int offset, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves paginated parking session history with optional search and filters.
    /// </summary>
    /// <param name="searchPlateOrCode">Search term matching license plate or slot code.</param>
    /// <param name="status">Optional status string (active, completed, lostticket).</param>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="pageNumber">1-indexed page number.</param>
    /// <param name="pageSize">Number of items per page.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Tuple containing paginated items and total match count.</returns>
    Task<(IReadOnlyList<ParkingSession> Items, int TotalCount)> GetHistoryPagedAsync(
        string? searchPlateOrCode,
        string? status,
        Guid? parkingLotId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the identifiers of the given sessions that have at least one lost-ticket document row, deleted or not.
    /// </summary>
    /// <param name="sessionIds">The sessions of one history page.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The subset of the given identifiers that have a lost-ticket document.</returns>
    Task<IReadOnlySet<Guid>> GetSessionIdsWithLostTicketAsync(
        IReadOnlyCollection<Guid> sessionIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());

    /// <summary>
    /// Retrieves paginated parking session history with optional search, status filtering (including lost tickets), and sorting.
    /// </summary>
    /// <param name="searchPlateOrCode">Search term matching license plate or slot code.</param>
    /// <param name="status">Optional status string (active, completed, lostticket).</param>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="pageNumber">1-indexed page number.</param>
    /// <param name="pageSize">Number of items per page.</param>
    /// <param name="sortBy">Optional sort column (entryTime, exitTime, duration, fee).</param>
    /// <param name="sortDir">Optional sort direction (asc, desc).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Tuple containing paginated items and total match count.</returns>
    Task<(IReadOnlyList<ParkingSession> Items, int TotalCount)> GetHistoryPagedAsync(
        string? searchPlateOrCode,
        string? status,
        Guid? parkingLotId,
        int pageNumber,
        int pageSize,
        string? sortBy,
        string? sortDir,
        CancellationToken cancellationToken = default) =>
        GetHistoryPagedAsync(searchPlateOrCode, status, parkingLotId, pageNumber, pageSize, cancellationToken);

    /// <summary>
    /// Tells whether a session is already linked to a booking.
    /// </summary>
    /// <param name="reservationId">Booking id.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True when a session holds this booking id.</returns>
    Task<bool> ExistsByReservationIdAsync(Guid reservationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new parking session entity to the repository.
    /// </summary>
    /// <param name="session">The parking session entity to insert.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task AddAsync(ParkingSession session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing parking session entity in the repository.
    /// </summary>
    /// <param name="session">The parking session entity to update.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task UpdateAsync(ParkingSession session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets session identifiers with license plate, vehicle type, and manual/auto entry flags for a parking lot.
    /// </summary>
    /// <param name="parkingLotId">The target parking lot identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>List of distinct <see cref="LotSessionReferenceMetadata"/> items for the parking lot.</returns>
    Task<IReadOnlyList<LotSessionReferenceMetadata>> GetSessionReferenceMetadataByLotAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves active parking sessions that have a registered owner or a scheduled booking end time.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of active sessions ordered by entry time.</returns>
    Task<IReadOnlyList<ParkingSession>> GetActiveSessionsWithOwnerAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves completed, reconciled parking sessions with a positive fee and a registered owner within an exit-time window.
    /// </summary>
    /// <param name="completedAfterUtc">Inclusive lower bound for <see cref="ParkingSession.ExitTimeUtc"/> (UTC).</param>
    /// <param name="completedBeforeUtc">Inclusive upper bound for <see cref="ParkingSession.ExitTimeUtc"/> (UTC).</param>
    /// <param name="limit">Maximum number of sessions to return.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of matching completed sessions ordered by exit time.</returns>
    Task<IReadOnlyList<ParkingSession>> GetCompletedWithFeeAsync(
        DateTime completedAfterUtc,
        DateTime completedBeforeUtc,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves active sessions whose booked end time has elapsed and that do not yet have a pending or relocated violation record.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of overstay sessions needing relocation.</returns>
    Task<IReadOnlyList<ParkingSession>> GetOverstaySessionsWithoutRelocationAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ParkingSession>>(Array.Empty<ParkingSession>());

    /// <summary>
    /// Retrieves the active parking session linked to the specified reservation identifier.
    /// </summary>
    /// <param name="reservationId">Reservation identifier.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active <see cref="ParkingSession"/> if found; otherwise <c>null</c>.</returns>
    Task<ParkingSession?> GetActiveByReservationIdAsync(
        Guid reservationId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<ParkingSession?>(null);

    /// <summary>
    /// Atomically claims the right to send a pre-expiry reminder for an active session and booked end milestone.
    /// Returns <c>false</c> when already sent for this <paramref name="expectedBookedEndUtc"/> and
    /// <paramref name="warningMinutes"/>, or when the session checked out, cancelled, or changed end time concurrently.
    /// </summary>
    /// <param name="sessionId">Parking session identifier.</param>
    /// <param name="expectedBookedEndUtc">Expected booked end time (UTC) evaluated by the sweep.</param>
    /// <param name="warningMinutes">Lead time threshold in minutes.</param>
    /// <param name="claimedAtUtc">Claim timestamp (UTC).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if the claim succeeded; otherwise <c>false</c>.</returns>
    Task<bool> TryClaimPreExpiryReminderAsync(
        Guid sessionId,
        DateTime expectedBookedEndUtc,
        int warningMinutes,
        DateTime claimedAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases a previously acquired pre-expiry reminder claim matching the exact timestamp and booked end time
    /// so a failed notification delivery can retry on the next sweep.
    /// </summary>
    /// <param name="sessionId">Parking session identifier.</param>
    /// <param name="expectedBookedEndUtc">Booked end time (UTC) that was claimed.</param>
    /// <param name="claimedAtUtc">Timestamp (UTC) returned when the claim was acquired.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task ReleasePreExpiryReminderClaimAsync(
        Guid sessionId,
        DateTime expectedBookedEndUtc,
        DateTime claimedAtUtc,
        CancellationToken cancellationToken = default);
}

public interface IUnitOfWork
{
    /// <summary>
    /// Commits all pending changes to the underlying database.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The number of state entries written to the database.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
