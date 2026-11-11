using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Tests.Shifts;

/// <summary>Small builders shared by the shift tests.</summary>
internal static class ShiftTestData
{
    private static readonly ConcurrentDictionary<(Guid LotId, string Name), LotPosition> Positions = new();

    /// <summary>A break start in the middle of the shift (null when there is no break).</summary>
    public static TimeOnly? MiddleBreak(TimeOnly start, TimeOnly end, int breakMinutes) =>
        Shift.DefaultBreakStart(start, end, breakMinutes);

    /// <summary>
    /// The position of the shift's lot with that name (one instance per lot + name). Tests that save assignments
    /// get it inserted by <see cref="MissingPositionsInterceptor"/>.
    /// </summary>
    public static LotPosition Position(Shift shift, string name = "Trực quầy") =>
        Positions.GetOrAdd((shift.ParkingLotId, name), key => LotPosition.Create(key.LotId, key.Name, 10, DateTimeOffset.UtcNow));

    /// <summary>Gets (or creates in the test DB) a position of a lot, for API requests that need a position ID.</summary>
    public static async Task<Guid> EnsurePositionIdAsync(ParkingDbContext db, Guid lotId, string name = "Cổng vào")
    {
        var existing = await db.LotPositions.FirstOrDefaultAsync(x => x.ParkingLotId == lotId && x.Name == name);
        if (existing != null)
        {
            return existing.Id;
        }

        var position = LotPosition.Create(lotId, name, 10, DateTimeOffset.UtcNow);
        db.LotPositions.Add(position);
        await db.SaveChangesAsync();
        return position.Id;
    }

    /// <summary>Inserts the in-memory test positions that newly added assignments point at.</summary>
    internal sealed class MissingPositionsInterceptor : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context is ParkingDbContext db)
            {
                var ids = db.ChangeTracker.Entries<ShiftAssignment>()
                    .Where(e => e.State == EntityState.Added)
                    .Select(e => e.Entity.PositionId)
                    .Distinct()
                    .ToList();
                foreach (var position in Positions.Values.Where(p => ids.Contains(p.Id)))
                {
                    var tracked = db.ChangeTracker.Entries<LotPosition>().Any(e => e.Entity.Id == position.Id);
                    if (!tracked && !await db.LotPositions.AnyAsync(x => x.Id == position.Id, cancellationToken))
                    {
                        db.LotPositions.Add(position);
                    }
                }
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
            SavingChangesAsync(eventData, result).AsTask().GetAwaiter().GetResult();
    }
}
