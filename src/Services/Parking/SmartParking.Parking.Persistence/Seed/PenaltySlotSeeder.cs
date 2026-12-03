using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Seed;

/// <summary>
/// Idempotent startup seeder ensuring every parking lot with active slots has at least one designated penalty area.
/// </summary>
public static class PenaltySlotSeeder
{
    /// <summary>
    /// Computes the target number of penalty slots for a lot: <c>max(2, ceil(5% of totalSlotCount))</c>.
    /// </summary>
    /// <param name="totalSlotCount">Total active slots in the parking lot.</param>
    /// <returns>The target penalty slot count (0 when the lot has no slots).</returns>
    public static int ComputeTargetCount(int totalSlotCount) =>
        totalSlotCount <= 0 ? 0 : Math.Max(2, (totalSlotCount + 19) / 20);

    /// <summary>
    /// Ensures every parking lot that currently has zero effective penalty slots has its penalty slots seeded.
    /// </summary>
    /// <param name="context">The parking database context.</param>
    /// <param name="logger">Optional logger for warnings and summary output.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The total number of slots newly marked as penalty slots.</returns>
    public static async Task<int> SeedAsync(
        ParkingDbContext context,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        var lotsWithPenaltyIds = await context.ParkingSlots
            .AsNoTracking()
            .Where(s => s.IsPenaltySlot || s.Zone.IsPenaltyZone)
            .Select(s => s.ParkingLotId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var candidateLots = await context.ParkingLots
            .AsNoTracking()
            .Where(l => !lotsWithPenaltyIds.Contains(l.Id))
            .OrderBy(l => l.CreatedAt)
            .ThenBy(l => l.Id)
            .ToListAsync(cancellationToken);

        if (candidateLots.Count == 0)
        {
            return 0;
        }

        var totalMarked = 0;
        foreach (var lot in candidateLots)
        {
            var lotSlots = await context.ParkingSlots
                .Include(s => s.Floor)
                .Include(s => s.Zone)
                .Where(s => s.ParkingLotId == lot.Id)
                .ToListAsync(cancellationToken);

            totalMarked += SeedLot(lot, lotSlots, logger);
        }

        if (totalMarked > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return totalMarked;
    }

    /// <summary>
    /// Marks up to <c>max(2, ceil(5% of total slots))</c> available slots at the end of the lowest non-maintenance floor
    /// for a single parking lot that currently has zero effective penalty slots.
    /// </summary>
    /// <param name="lot">Target parking lot.</param>
    /// <param name="activeLotSlots">Slots belonging to the lot (with Floor and Zone loaded).</param>
    /// <param name="logger">Optional logger for partial-seed or missing-floor warnings.</param>
    /// <returns>Number of slots marked as penalty slots.</returns>
    public static int SeedLot(
        ParkingLot lot,
        IReadOnlyCollection<ParkingSlot> activeLotSlots,
        ILogger? logger = null)
    {
        var activeSlots = activeLotSlots.Where(s => s.IsActive).ToList();
        if (activeSlots.Count == 0 || activeSlots.Any(s => s.IsEffectivePenaltySlot))
        {
            return 0;
        }

        var targetCount = ComputeTargetCount(activeSlots.Count);

        var lowestFloorGroup = activeSlots
            .Where(s => s.Floor != null && s.Floor.IsActive && s.Floor.Status != FloorStatus.Maintenance)
            .GroupBy(s => s.Floor)
            .OrderBy(g => g.Key.FloorNumber)
            .FirstOrDefault();

        if (lowestFloorGroup == null)
        {
            logger?.LogWarning(
                "Cannot seed penalty slots for parking lot {LotCode} ({LotId}): no open floor with active slots found.",
                lot.Code,
                lot.Id);
            return 0;
        }

        // Order by zone code then slot code so penalty slots sit consistently at the tail of the lowest open floor.
        var availableCandidates = lowestFloorGroup
            .OrderBy(s => s.Zone?.ZoneCode ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.SlotCode, StringComparer.OrdinalIgnoreCase)
            .Where(s => s.Status == SlotStatus.Available &&
                        !s.ReservedByUserId.HasValue &&
                        !s.ReservedByReservationId.HasValue)
            .ToList();

        var selected = availableCandidates.TakeLast(targetCount).ToList();
        foreach (var slot in selected)
        {
            slot.SetPenaltySlot(true);
        }

        if (selected.Count < targetCount)
        {
            logger?.LogWarning(
                "Parking lot {LotCode} ({LotId}) only had {MarkedCount}/{TargetCount} available slots on floor {FloorNumber} to mark as penalty slots.",
                lot.Code,
                lot.Id,
                selected.Count,
                targetCount,
                lowestFloorGroup.Key.FloorNumber);
        }

        return selected.Count;
    }
}
