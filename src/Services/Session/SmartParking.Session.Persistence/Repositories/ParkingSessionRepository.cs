using System.Data;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Persistence.Context;

namespace SmartParking.Session.Persistence.Repositories;

public class ParkingSessionRepository : IParkingSessionRepository
{
    private readonly SessionDbContext _context;

    /// <inheritdoc />
    public Task<bool> HasActiveSessionOnSlotAsync(Guid parkingLotId, string slotCode, CancellationToken cancellationToken = default)
    {
        var code = slotCode.Trim().ToUpperInvariant();
        var isId = Guid.TryParse(code, out var slotId);
        return _context.ParkingSessions.AsNoTracking().AnyAsync(x =>
            x.ParkingLotId == parkingLotId && x.Status == ParkingSessionStatus.Active &&
            (isId ? x.SlotId == slotId : x.SlotCode == code), cancellationToken);
    }

    public ParkingSessionRepository(SessionDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Retrieves a single parking session entity by its unique ID.
    /// </summary>
    /// <param name="id">The parking session ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The matching parking session entity, or null if not found.</returns>
    public async Task<ParkingSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSessions
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <summary>
    /// Looks up an active parking session by normalized license plate.
    /// </summary>
    /// <param name="normalizedPlate">The normalized license plate string without special symbols.</param>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active parking session, or null if not found.</returns>
    public async Task<ParkingSession?> GetActiveByNormalizedPlateAsync(
        string normalizedPlate,
        Guid? parkingLotId = null,
        CancellationToken cancellationToken = default)
    {
        var norm = normalizedPlate.Trim().ToUpperInvariant();
        var query = _context.ParkingSessions
            .Where(x => x.Status == ParkingSessionStatus.Active && x.NormalizedEntryPlate == norm);

        if (parkingLotId.HasValue && parkingLotId.Value != Guid.Empty)
        {
            query = query.Where(x => x.ParkingLotId == parkingLotId.Value);
        }

        return await query
            .OrderByDescending(x => x.EntryTimeUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Queries active sessions across a batch of normalized plates in a single projection query using the active plate index.
    /// </summary>
    /// <param name="normalizedPlates">Collection of normalized license plates.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary mapping each active normalized plate to its reservation ID (null for walk-ins).</returns>
    public async Task<IReadOnlyDictionary<string, Guid?>> GetActiveReservationIdsByNormalizedPlatesAsync(
        IReadOnlyCollection<string> normalizedPlates,
        CancellationToken cancellationToken = default)
    {
        var distinctPlates = normalizedPlates
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (distinctPlates.Length == 0)
        {
            return new Dictionary<string, Guid?>(StringComparer.OrdinalIgnoreCase);
        }

        var rows = await _context.ParkingSessions
            .AsNoTracking()
            .Where(x => x.Status == ParkingSessionStatus.Active && distinctPlates.Contains(x.NormalizedEntryPlate))
            .OrderByDescending(x => x.EntryTimeUtc)
            .Select(x => new { x.NormalizedEntryPlate, x.ReservationId })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<string, Guid?>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            result.TryAdd(row.NormalizedEntryPlate, row.ReservationId);
        }
        return result;
    }

    /// <summary>
    /// Looks up an active parking session by occupied slot code.
    /// </summary>
    /// <param name="slotCode">The slot code string.</param>
    /// <param name="parkingLotId">Optional parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active parking session, or null if slot is vacant.</returns>
    /// <inheritdoc />
    public async Task<ParkingSession?> GetActiveByTicketNumberAsync(
        string ticketNumber,
        Guid? parkingLotId = null,
        CancellationToken cancellationToken = default)
    {
        var number = SessionTicketNumber.Normalize(ticketNumber);
        var isShort = SessionTicketNumber.IsShort(number);
        if (!isShort && !SessionTicketNumber.IsFull(number))
        {
            return null;
        }

        var query = _context.ParkingSessions.Where(x => x.Status == ParkingSessionStatus.Active);
        if (parkingLotId.HasValue && parkingLotId.Value != Guid.Empty)
        {
            query = query.Where(x => x.ParkingLotId == parkingLotId.Value);
        }

        if (!isShort)
        {
            return await query.FirstOrDefaultAsync(x => x.SessionCode == number, cancellationToken);
        }

        // The short form must point to a single car; two active tickets ending the same way need the whole number.
        var matches = await query.Where(x => x.SessionCode.EndsWith("-" + number)).Take(2).ToListAsync(cancellationToken);
        return matches.Count == 1 ? matches[0] : null;
    }

    public async Task<ParkingSession?> GetActiveBySlotCodeAsync(
        string slotCode,
        Guid? parkingLotId = null,
        CancellationToken cancellationToken = default)
    {
        var code = slotCode.Trim().ToUpperInvariant();
        var query = _context.ParkingSessions
            .Where(x => x.Status == ParkingSessionStatus.Active && x.SlotCode != string.Empty && (x.SlotCode == code || x.SlotCode.EndsWith(code) || code.EndsWith(x.SlotCode)));

        if (parkingLotId.HasValue && parkingLotId.Value != Guid.Empty)
        {
            query = query.Where(x => x.ParkingLotId == parkingLotId.Value);
        }

        return await query
            .OrderByDescending(x => x.EntryTimeUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves all parking sessions associated with a specific customer owner user ID.
    /// </summary>
    /// <param name="ownerUserId">The owner user ID.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of parking sessions.</returns>
    public async Task<IReadOnlyList<ParkingSession>> GetByOwnerUserIdAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSessions
            .AsNoTracking()
            .Where(x => x.OwnerUserId == ownerUserId)
            .OrderByDescending(x => x.EntryTimeUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParkingSession>> GetActiveByOwnerUserIdAsync(
        Guid ownerUserId, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSessions.AsNoTracking()
            .Where(x => x.OwnerUserId == ownerUserId && x.Status == ParkingSessionStatus.Active)
            .OrderByDescending(x => x.EntryTimeUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ParkingSession>> GetCompletedByOwnerAndPlateAsync(
        Guid ownerId, string plate, int offset, int limit, CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSessions.AsNoTracking()
            .Where(x => x.OwnerUserId == ownerId && x.NormalizedEntryPlate == plate && x.Status == ParkingSessionStatus.Completed)
            .OrderByDescending(x => x.EntryTimeUtc)
            .ThenByDescending(x => x.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves a paginated list of parking session history filtered by search term, status, and lot ID.
    /// </summary>
    /// <param name="searchPlateOrCode">Optional search query matching session code, slot, or license plate.</param>
    /// <param name="status">Optional status filter (e.g. 'active', 'completed').</param>
    /// <param name="parkingLotId">Optional parking lot ID filter.</param>
    /// <param name="pageNumber">1-indexed page number.</param>
    /// <param name="pageSize">Number of items per page.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Tuple containing the paged items and total match count.</returns>
    public Task<(IReadOnlyList<ParkingSession> Items, int TotalCount)> GetHistoryPagedAsync(
        string? searchPlateOrCode,
        string? status,
        Guid? parkingLotId,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default) =>
        GetHistoryPagedAsync(searchPlateOrCode, status, parkingLotId, pageNumber, pageSize, null, null, cancellationToken);

    /// <summary>
    /// Retrieves a paginated list of parking session history filtered by search term, status, and lot ID with optional sorting.
    /// </summary>
    /// <param name="searchPlateOrCode">Optional search query matching session code, slot, or license plate.</param>
    /// <param name="status">Optional status filter (e.g. 'active', 'completed', 'lostticket').</param>
    /// <param name="parkingLotId">Optional parking lot ID filter.</param>
    /// <param name="pageNumber">1-indexed page number.</param>
    /// <param name="pageSize">Number of items per page.</param>
    /// <param name="sortBy">Optional sort column (entryTime, exitTime, duration, fee).</param>
    /// <param name="sortDir">Optional sort direction (asc, desc).</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>Tuple containing the paged items and total match count.</returns>
    public async Task<(IReadOnlyList<ParkingSession> Items, int TotalCount)> GetHistoryPagedAsync(
        string? searchPlateOrCode,
        string? status,
        Guid? parkingLotId,
        int pageNumber,
        int pageSize,
        string? sortBy,
        string? sortDir,
        CancellationToken cancellationToken = default)
    {
        var query = _context.ParkingSessions.AsNoTracking().AsQueryable();

        if (parkingLotId.HasValue && parkingLotId.Value != Guid.Empty)
        {
            query = query.Where(x => x.ParkingLotId == parkingLotId.Value);
        }

        if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            var cleanStatus = status.Trim().ToLowerInvariant();
            if (cleanStatus is "active" or "đang đỗ" or "dang do")
            {
                query = query.Where(x => x.Status == ParkingSessionStatus.Active);
            }
            else if (cleanStatus is "completed" or "đã ra bãi" or "da ra bai" or "đã ra" or "da ra")
            {
                query = query.Where(x => x.Status == ParkingSessionStatus.Completed);
            }
            else if (cleanStatus is "lostticket" or "lost_ticket" or "lost-ticket" or "mất vé" or "mat ve")
            {
                // Match both lost-ticket document rows and legacy lost-ticket notes.
                query = query.Where(x =>
                    _context.LostTicketDocuments.Any(d => d.SessionId == x.Id) ||
                    (x.Notes != null && x.Notes.Contains("Khách mất vé:")));
            }
        }

        if (!string.IsNullOrWhiteSpace(searchPlateOrCode))
        {
            var rawSearch = searchPlateOrCode.Trim();
            var normSearch = SmartParking.Session.Domain.ValueObjects.LicensePlateNormalizer.Normalize(rawSearch);

            query = query.Where(x =>
                x.SessionCode.Contains(rawSearch) ||
                x.SlotCode.Contains(rawSearch) ||
                x.EntryLicensePlate.Contains(rawSearch) ||
                x.NormalizedEntryPlate.Contains(normSearch) ||
                (x.ExitLicensePlate != null && x.ExitLicensePlate.Contains(rawSearch)) ||
                (x.NormalizedExitPlate != null && x.NormalizedExitPlate.Contains(normSearch)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var safePageNumber = Math.Max(1, pageNumber);
        var safePageSize = Math.Clamp(pageSize, 1, 100);
        var orderedQuery = ApplyHistoryOrdering(query, sortBy, sortDir);

        var items = await orderedQuery
            .Skip((safePageNumber - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    /// <summary>
    /// Gets the identifiers of the given sessions that have at least one lost-ticket document row, deleted or not.
    /// </summary>
    /// <param name="sessionIds">The sessions of one history page.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The subset of the given identifiers that have a lost-ticket document.</returns>
    public async Task<IReadOnlySet<Guid>> GetSessionIdsWithLostTicketAsync(
        IReadOnlyCollection<Guid> sessionIds,
        CancellationToken cancellationToken = default)
    {
        if (sessionIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = await _context.LostTicketDocuments
            .AsNoTracking()
            .Where(d => sessionIds.Contains(d.SessionId))
            .Select(d => d.SessionId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return ids.ToHashSet();
    }

    /// <summary>
    /// Applies server-side ordering to the parking session history query.
    /// </summary>
    /// <param name="query">Filtered parking session query.</param>
    /// <param name="sortBy">Requested sort column (entryTime, exitTime, duration, fee).</param>
    /// <param name="sortDir">Requested sort direction (asc or desc).</param>
    /// <returns>An ordered <see cref="IOrderedQueryable{T}"/> of parking sessions.</returns>
    private IOrderedQueryable<ParkingSession> ApplyHistoryOrdering(
        IQueryable<ParkingSession> query,
        string? sortBy,
        string? sortDir)
    {
        var ascending = string.Equals(sortDir?.Trim(), "asc", StringComparison.OrdinalIgnoreCase);
        var cleanSort = sortBy?.Trim().ToLowerInvariant();
        var nowUtc = DateTime.UtcNow;

        return cleanSort switch
        {
            "entrytime" => ascending
                ? query.OrderBy(x => x.EntryTimeUtc).ThenBy(x => x.Id)
                : query.OrderByDescending(x => x.EntryTimeUtc).ThenByDescending(x => x.Id),

            "exittime" => ascending
                ? query.OrderByDescending(x => x.ExitTimeUtc.HasValue)
                    .ThenBy(x => x.ExitTimeUtc)
                    .ThenBy(x => x.EntryTimeUtc)
                    .ThenBy(x => x.Id)
                : query.OrderByDescending(x => x.ExitTimeUtc.HasValue)
                    .ThenByDescending(x => x.ExitTimeUtc)
                    .ThenByDescending(x => x.EntryTimeUtc)
                    .ThenByDescending(x => x.Id),

            "duration" => _context.Database.IsSqlServer()
                ? (ascending
                    ? query.OrderBy(x => x.TotalDurationMinutes ?? EF.Functions.DateDiffMinute(x.EntryTimeUtc, nowUtc)).ThenBy(x => x.Id)
                    : query.OrderByDescending(x => x.TotalDurationMinutes ?? EF.Functions.DateDiffMinute(x.EntryTimeUtc, nowUtc)).ThenByDescending(x => x.Id))
                : (ascending
                    ? query.OrderBy(x => x.TotalDurationMinutes ?? (int)Math.Ceiling((nowUtc - x.EntryTimeUtc).TotalMinutes)).ThenBy(x => x.Id)
                    : query.OrderByDescending(x => x.TotalDurationMinutes ?? (int)Math.Ceiling((nowUtc - x.EntryTimeUtc).TotalMinutes)).ThenByDescending(x => x.Id)),

            "fee" => ascending
                ? query.OrderBy(x => x.TotalFeeVnd).ThenBy(x => x.Id)
                : query.OrderByDescending(x => x.TotalFeeVnd).ThenByDescending(x => x.Id),

            _ => query.OrderByDescending(x => x.ExitTimeUtc ?? x.EntryTimeUtc).ThenByDescending(x => x.Id),
        };
    }

    /// <summary>
    /// Asynchronously stages a new parking session entity for addition to the database context.
    /// </summary>
    /// <param name="session">The parking session entity to insert.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous add operation.</returns>
    public async Task AddAsync(ParkingSession session, CancellationToken cancellationToken = default)
    {
        await _context.ParkingSessions.AddAsync(session, cancellationToken);
    }

    /// <summary>
    /// Tells whether a session is already linked to a booking.
    /// </summary>
    /// <param name="reservationId">Booking id.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True when a session holds this booking id.</returns>
    public Task<bool> ExistsByReservationIdAsync(Guid reservationId, CancellationToken cancellationToken = default) =>
        _context.ParkingSessions.AnyAsync(x => x.ReservationId == reservationId, cancellationToken);

    /// <summary>
    /// Marks an existing parking session entity as updated in the database context.
    /// </summary>
    /// <param name="session">The parking session entity to update.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A completed task representing the update operation.</returns>
    public Task UpdateAsync(ParkingSession session, CancellationToken cancellationToken = default)
    {
        _context.ParkingSessions.Update(session);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LotSessionReferenceMetadata>> GetSessionReferenceMetadataByLotAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        var rows = await _context.ParkingSessions
            .AsNoTracking()
            .Where(s => s.ParkingLotId == parkingLotId)
            .Select(s => new
            {
                s.Id,
                s.EntryLicensePlate,
                s.ExitLicensePlate,
                s.VehicleType,
                s.BodyType,
                s.EntryAutoAccepted,
                HasReservation = s.ReservationId != null,
            })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(s => s.Id)
            .Select(g =>
            {
                var first = g.First();
                var plate = string.IsNullOrWhiteSpace(first.ExitLicensePlate)
                    ? first.EntryLicensePlate
                    : first.ExitLicensePlate;
                return new LotSessionReferenceMetadata(
                    first.Id,
                    plate ?? string.Empty,
                    first.VehicleType ?? string.Empty,
                    first.BodyType,
                    first.EntryAutoAccepted,
                    first.HasReservation);
            })
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParkingSession>> GetActiveSessionsWithOwnerAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSessions
            .AsNoTracking()
            .Where(x => x.Status == ParkingSessionStatus.Active &&
                        (x.OwnerUserId != null || x.BookedEndTimeUtc != null))
            .OrderBy(x => x.EntryTimeUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParkingSession>> GetCompletedWithFeeAsync(
        DateTime completedAfterUtc,
        DateTime completedBeforeUtc,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return Array.Empty<ParkingSession>();
        }

        return await _context.ParkingSessions
            .AsNoTracking()
            .Where(x => x.Status == ParkingSessionStatus.Completed &&
                        x.TotalFeeVnd > 0 &&
                        x.OwnerUserId != null &&
                        !x.FeePendingReconciliation &&
                        x.ExitTimeUtc != null &&
                        x.ExitTimeUtc >= completedAfterUtc &&
                        x.ExitTimeUtc <= completedBeforeUtc)
            .OrderBy(x => x.ExitTimeUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParkingSession>> GetOverstaySessionsWithoutRelocationAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        return await _context.ParkingSessions
            .AsNoTracking()
            .Where(s => s.Status == ParkingSessionStatus.Active &&
                        s.BookedEndTimeUtc != null &&
                        s.BookedEndTimeUtc <= nowUtc &&
                        !_context.SlotViolationRecords.Any(v =>
                            v.SessionId == s.Id &&
                            (v.Status == ViolationRelocationStatus.PendingRelocation ||
                             v.Status == ViolationRelocationStatus.Relocated)))
            .OrderBy(s => s.BookedEndTimeUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ParkingSession?> GetActiveByReservationIdAsync(
        Guid reservationId,
        CancellationToken cancellationToken = default)
    {
        if (reservationId == Guid.Empty)
        {
            return null;
        }

        return await _context.ParkingSessions
            .FirstOrDefaultAsync(
                x => x.ReservationId == reservationId && x.Status == ParkingSessionStatus.Active,
                cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> TryClaimPreExpiryReminderAsync(
        Guid sessionId,
        DateTime expectedBookedEndUtc,
        int warningMinutes,
        DateTime claimedAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (warningMinutes <= 0)
        {
            return false;
        }

        var normalizedEndUtc = DateTime.SpecifyKind(expectedBookedEndUtc, DateTimeKind.Utc);
        var normalizedClaimedUtc = DateTime.SpecifyKind(claimedAtUtc, DateTimeKind.Utc);

        await using var transaction = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null
            ? await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            : null;

        if (_context.Database.IsSqlServer())
        {
            var lockResource = $"session-pre-expiry:{sessionId:N}";
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"EXEC sp_getapplock @Resource = {lockResource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;",
                cancellationToken);
        }

        // Re-verify live session state under lock so concurrent checkout, cancellation, or extension aborts the reminder.
        var stillEligible = await _context.ParkingSessions
            .AsNoTracking()
            .AnyAsync(
                x => x.Id == sessionId &&
                     x.Status == ParkingSessionStatus.Active &&
                     x.OwnerUserId != null &&
                     x.BookedEndTimeUtc == normalizedEndUtc,
                cancellationToken);

        if (!stillEligible)
        {
            return false;
        }

        var existing = await _context.SessionPreExpiryReminders
            .FirstOrDefaultAsync(x => x.SessionId == sessionId, cancellationToken);

        if (existing != null &&
            existing.LastBookedEndTimeUtc == normalizedEndUtc &&
            existing.LastWarningMinutes == warningMinutes)
        {
            return false;
        }

        if (existing != null)
        {
            existing.UpdateMilestone(normalizedEndUtc, warningMinutes, normalizedClaimedUtc);
        }
        else
        {
            var staleEntry = _context.ChangeTracker.Entries<SessionPreExpiryReminder>()
                .FirstOrDefault(e => e.Entity.SessionId == sessionId);
            if (staleEntry != null)
            {
                staleEntry.State = EntityState.Detached;
            }

            await _context.SessionPreExpiryReminders.AddAsync(
                SessionPreExpiryReminder.Create(sessionId, normalizedEndUtc, warningMinutes, normalizedClaimedUtc),
                cancellationToken);
        }

        await _context.SaveChangesAsync(cancellationToken);

        if (transaction != null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return true;
    }

    /// <inheritdoc />
    public async Task ReleasePreExpiryReminderClaimAsync(
        Guid sessionId,
        DateTime expectedBookedEndUtc,
        DateTime claimedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var normalizedEndUtc = DateTime.SpecifyKind(expectedBookedEndUtc, DateTimeKind.Utc);
        var normalizedClaimedUtc = DateTime.SpecifyKind(claimedAtUtc, DateTimeKind.Utc);

        if (_context.Database.IsRelational())
        {
            await _context.SessionPreExpiryReminders
                .Where(x => x.SessionId == sessionId &&
                            x.LastBookedEndTimeUtc == normalizedEndUtc &&
                            x.SentAtUtc == normalizedClaimedUtc)
                .ExecuteDeleteAsync(cancellationToken);

            var tracked = _context.ChangeTracker.Entries<SessionPreExpiryReminder>()
                .FirstOrDefault(e => e.Entity.SessionId == sessionId);
            if (tracked != null)
            {
                tracked.State = EntityState.Detached;
            }
            return;
        }

        var existing = await _context.SessionPreExpiryReminders
            .FirstOrDefaultAsync(
                x => x.SessionId == sessionId &&
                     x.LastBookedEndTimeUtc == normalizedEndUtc &&
                     x.SentAtUtc == normalizedClaimedUtc,
                cancellationToken);
        if (existing != null)
        {
            _context.SessionPreExpiryReminders.Remove(existing);
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
