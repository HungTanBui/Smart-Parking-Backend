using System.Data;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="IStaffAssignmentWriter"/>.</summary>
public class StaffAssignmentWriter : IStaffAssignmentWriter
{
    private readonly ParkingDbContext _context;

    /// <summary>Creates the writer over the Parking database context.</summary>
    public StaffAssignmentWriter(ParkingDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Serializable range locks on IX_StaffAssignments_StaffUserId_IsActive stop a second transaction from
    /// inserting the same person between our check and our insert; the loser of a deadlock is retried by the
    /// execution strategy and then sees the person as taken.
    /// </summary>
    public async Task<bool> TryAddIfStaffUnassignedAsync(StaffAssignment assignment, CancellationToken cancellationToken)
    {
        try
        {
            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

                var taken = await _context.StaffAssignments
                    .AnyAsync(a => a.StaffUserId == assignment.StaffUserId && a.IsActive, cancellationToken);
                if (taken)
                {
                    return false;
                }

                _context.StaffAssignments.Add(assignment);
                try
                {
                    await _context.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                catch
                {
                    // Detach so a retry starts clean instead of inserting the tracked entity twice
                    _context.Entry(assignment).State = EntityState.Detached;
                    throw;
                }

                return true;
            });
        }
        catch (Exception ex) when (ex is DbUpdateException || (ex is InvalidOperationException && ex.Message.Contains("transient failure", StringComparison.OrdinalIgnoreCase)))
        {
            var isTaken = await _context.StaffAssignments
                .AnyAsync(a => a.StaffUserId == assignment.StaffUserId && a.IsActive, cancellationToken);
            if (isTaken)
            {
                return false;
            }
            throw;
        }
    }

    /// <summary>
    /// Same serializable range locks as <see cref="TryAddIfStaffUnassignedAsync"/>, so a concurrent assign of the
    /// same person waits for (or loses to) the transfer.
    /// </summary>
    public async Task<bool> TryTransferAsync(
        IReadOnlyCollection<Guid> expectedActiveIds,
        StaffAssignment replacement,
        string endNote,
        CancellationToken cancellationToken)
    {
        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            var active = await _context.StaffAssignments
                .Where(a => a.StaffUserId == replacement.StaffUserId && a.IsActive)
                .ToListAsync(cancellationToken);
            if (active.Count != expectedActiveIds.Count || active.Any(a => !expectedActiveIds.Contains(a.Id)))
            {
                return false;
            }

            foreach (var previous in active)
            {
                previous.Deactivate(replacement.AssignedFrom, endNote);
            }

            _context.StaffAssignments.Add(replacement);
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                // Detach so a retry does not insert the replacement twice; the ended assignments are tracked and
                // simply ended again by the retry
                _context.Entry(replacement).State = EntityState.Detached;
                throw;
            }

            return true;
        });
    }
}
