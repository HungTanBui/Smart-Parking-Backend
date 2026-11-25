using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="IParkingPolicyRepository"/>.</summary>
public class ParkingPolicyRepository : IParkingPolicyRepository
{
    // SQL Server: duplicate key in a unique index (2601) or unique constraint (2627), as in UnitOfWork
    private static readonly int[] UniqueViolationErrors = [2601, 2627];

    private readonly ParkingDbContext _context;

    /// <summary>
    /// Creates the repository over the parking database context.
    /// </summary>
    /// <param name="context">The database context.</param>
    public ParkingPolicyRepository(ParkingDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// The draft or the published version of a lot (tracked).
    /// </summary>
    /// <param name="parkingLotId">Lot; null = SPACEIN default policy.</param>
    /// <param name="status">Draft or Published.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The version, or null when there is none.</returns>
    public Task<ParkingPolicyVersion?> GetByStatusAsync(Guid? parkingLotId, ParkingPolicyStatus status, CancellationToken cancellationToken = default) =>
        _context.ParkingPolicyVersions
            .Where(x => x.ParkingLotId == parkingLotId && x.Status == status)
            .OrderByDescending(x => x.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Highest version number the lot has published.
    /// </summary>
    /// <param name="parkingLotId">Lot; null = SPACEIN default policy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The highest number, 0 when none.</returns>
    public async Task<int> GetLatestPublishedVersionNumberAsync(Guid? parkingLotId, CancellationToken cancellationToken = default) =>
        await _context.ParkingPolicyVersions
            .Where(x => x.ParkingLotId == parkingLotId && x.Status != ParkingPolicyStatus.Draft)
            .Select(x => (int?)x.VersionNumber)
            .MaxAsync(cancellationToken) ?? 0;

    /// <summary>
    /// The lot's own published and superseded versions, newest first, at most
    /// <see cref="IParkingPolicyRepository.MaxHistoryEntries"/>, with clause and acceptance counts in one statement.
    /// </summary>
    /// <param name="parkingLotId">Lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The newest versions, empty when none.</returns>
    public async Task<IReadOnlyList<PolicyHistoryEntry>> GetPublishedHistoryAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        var rows = await PublishedHistoryQuery(parkingLotId).ToListAsync(cancellationToken);
        return rows.Select(ToEntry).ToList();
    }

    /// <summary>
    /// Raw SQL for the history list. Raw because LINQ cannot count the elements of a JSON column: OPENJSON counts
    /// the clauses inside SQL Server, so ClausesJson only feeds OPENJSON and is never sent to the application.
    /// Values are passed as parameters (FormattableString), never concatenated.
    /// </summary>
    /// <param name="parkingLotId">Lot.</param>
    /// <returns>The query (not executed).</returns>
    private IQueryable<PolicyHistoryRow> PublishedHistoryQuery(Guid parkingLotId) =>
        _context.Database.SqlQuery<PolicyHistoryRow>($"""
            SELECT TOP ({IParkingPolicyRepository.MaxHistoryEntries})
                v.Id, v.VersionNumber, v.Title, v.Status, v.PublishedAtUtc, v.UpdatedAtUtc,
                (SELECT COUNT(*) FROM OPENJSON(v.ClausesJson)) AS ClauseCount,
                (SELECT COUNT(*) FROM ParkingPolicyAcceptances a WHERE a.PolicyVersionId = v.Id) AS AcceptanceCount
            FROM ParkingPolicyVersions v
            WHERE v.ParkingLotId = {parkingLotId} AND v.Status <> {(byte)ParkingPolicyStatus.Draft}
            ORDER BY v.VersionNumber DESC
            """);

    /// <summary>
    /// Maps a raw history row to the domain shape.
    /// </summary>
    /// <param name="row">Row read by <see cref="PublishedHistoryQuery"/>.</param>
    /// <returns>The history entry.</returns>
    /// <exception cref="InvalidOperationException">A published or superseded row has no publish time (corrupt data).</exception>
    private static PolicyHistoryEntry ToEntry(PolicyHistoryRow row) =>
        new(
            row.Id,
            row.VersionNumber,
            row.Title,
            (ParkingPolicyStatus)row.Status,
            // Raw SQL rows bypass the entity converters, so mark the stored UTC values explicitly
            DateTime.SpecifyKind(
                row.PublishedAtUtc ?? throw new InvalidOperationException($"Parking policy version {row.Id} was never published."),
                DateTimeKind.Utc),
            DateTime.SpecifyKind(row.UpdatedAtUtc, DateTimeKind.Utc),
            row.ClauseCount,
            row.AcceptanceCount);

    /// <summary>
    /// One of the lot's own published or superseded versions with its acceptance count.
    /// </summary>
    /// <param name="parkingLotId">Lot the version must belong to.</param>
    /// <param name="policyVersionId">Version id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The version, or null.</returns>
    public Task<PolicyVersionWithAcceptances?> GetPublishedVersionAsync(Guid parkingLotId, Guid policyVersionId, CancellationToken cancellationToken = default) =>
        WithAcceptanceCounts(PublishedOfLot(parkingLotId).Where(x => x.Id == policyVersionId))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Untracked versions of a lot that were ever published. A non-null lot id excludes the SPACEIN default.
    /// </summary>
    /// <param name="parkingLotId">Lot.</param>
    /// <returns>The query.</returns>
    private IQueryable<ParkingPolicyVersion> PublishedOfLot(Guid parkingLotId) =>
        _context.ParkingPolicyVersions
            .AsNoTracking()
            .Where(x => x.ParkingLotId == parkingLotId && x.Status != ParkingPolicyStatus.Draft);

    /// <summary>
    /// Pairs each version with its acceptance count as a correlated subquery (one SQL statement, no N+1;
    /// served by the index on ParkingPolicyAcceptances.PolicyVersionId).
    /// </summary>
    /// <param name="versions">Versions to count acceptances for.</param>
    /// <returns>The projected query.</returns>
    private IQueryable<PolicyVersionWithAcceptances> WithAcceptanceCounts(IQueryable<ParkingPolicyVersion> versions) =>
        versions.Select(v => new PolicyVersionWithAcceptances(
            v,
            _context.ParkingPolicyAcceptances.Count(a => a.PolicyVersionId == v.Id)));

    /// <summary>
    /// Adds a new version.
    /// </summary>
    /// <param name="version">The version to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the version is tracked.</returns>
    public async Task AddVersionAsync(ParkingPolicyVersion version, CancellationToken cancellationToken = default) =>
        await _context.ParkingPolicyVersions.AddAsync(version, cancellationToken);

    /// <summary>
    /// Supersedes the current version and publishes the draft as two saves inside one transaction, wrapped in the
    /// execution strategy (required with retry-on-failure). Same shape as <c>StaffAssignmentWriter</c>.
    /// </summary>
    /// <param name="parkingLotId">Lot.</param>
    /// <param name="publishedBy">Manager or admin who publishes.</param>
    /// <param name="nowUtc">Current UTC time.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>False when the lot has no draft; true when the draft is now in force.</returns>
    /// <exception cref="ConcurrencyException">A version changed status after it was read (parallel publish, save or discard).</exception>
    /// <exception cref="UniqueConstraintViolationException">A parallel request published first.</exception>
    public async Task<bool> PublishDraftAsync(Guid parkingLotId, Guid publishedBy, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var strategy = _context.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

                var draft = await GetByStatusAsync(parkingLotId, ParkingPolicyStatus.Draft, cancellationToken);
                if (draft == null)
                {
                    return false;
                }

                var current = await GetByStatusAsync(parkingLotId, ParkingPolicyStatus.Published, cancellationToken);
                try
                {
                    if (current != null)
                    {
                        current.Supersede(nowUtc);
                        await _context.SaveChangesAsync(cancellationToken);
                    }

                    var versionNumber = await GetLatestPublishedVersionNumberAsync(parkingLotId, cancellationToken) + 1;
                    draft.Publish(versionNumber, publishedBy, nowUtc);
                    await _context.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                catch
                {
                    // The transaction rolls back: detach so a retry (or the caller) reads the rows again
                    // instead of trusting in-memory states that were never committed.
                    Detach(draft);
                    Detach(current);
                    throw;
                }

                return true;
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && UniqueViolationErrors.Contains(sql.Number))
        {
            throw new UniqueConstraintViolationException(ex);
        }
    }

    /// <summary>
    /// Stops tracking a version, if any.
    /// </summary>
    /// <param name="version">The version; null is ignored.</param>
    private void Detach(ParkingPolicyVersion? version)
    {
        if (version != null)
        {
            _context.Entry(version).State = EntityState.Detached;
        }
    }

    /// <summary>
    /// Removes a draft that was never published.
    /// </summary>
    /// <param name="draft">The draft to remove.</param>
    public void RemoveDraft(ParkingPolicyVersion draft) =>
        _context.ParkingPolicyVersions.Remove(draft);

    /// <summary>
    /// The user's acceptance of a version (read-only).
    /// </summary>
    /// <param name="userId">Customer.</param>
    /// <param name="policyVersionId">Version.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The acceptance, or null.</returns>
    public Task<ParkingPolicyAcceptance?> GetAcceptanceAsync(Guid userId, Guid policyVersionId, CancellationToken cancellationToken = default) =>
        _context.ParkingPolicyAcceptances
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == userId && x.PolicyVersionId == policyVersionId, cancellationToken);

    /// <summary>
    /// Adds an acceptance.
    /// </summary>
    /// <param name="acceptance">The acceptance to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the acceptance is tracked.</returns>
    public async Task AddAcceptanceAsync(ParkingPolicyAcceptance acceptance, CancellationToken cancellationToken = default) =>
        await _context.ParkingPolicyAcceptances.AddAsync(acceptance, cancellationToken);
}
