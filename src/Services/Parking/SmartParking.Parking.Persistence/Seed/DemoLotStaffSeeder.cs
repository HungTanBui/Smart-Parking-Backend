using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Shared.Contracts.Seed;

namespace SmartParking.Parking.Infrastructure.Persistence.Seed;

/// <summary>
/// Puts the demo managers and demo staff (<see cref="DemoAccounts"/>) on all four demo lots, so the Workforce demo
/// schedule has a lot owner and people on duty. Only adds what is missing.
/// </summary>
public static class DemoLotStaffSeeder
{
    /// <summary>Note written on assignments made by this seeder.</summary>
    public const string Note = "demo-data";

    /// <summary>Code of the second demo lot ("Bãi xe ngoài trời B").</summary>
    public const string OutdoorLotCode = "lot-outdoor";

    /// <summary>
    /// Assigns the demo managers and puts the demo staff on duty across all four demo lots.
    /// </summary>
    /// <param name="context">The Parking database context.</param>
    /// <param name="now">Current UTC time.</param>
    /// <returns>The number of staff assignments created.</returns>
    public static async Task<int> SeedAsync(ParkingDbContext context, DateTimeOffset now)
    {
        var created = await SeedLotAsync(
            context, ParkingDataSeeder.SeedLotCode, DemoAccounts.MultiFloorManager.UserId,
            [DemoAccounts.MultiFloorStaff.UserId], now);
        created += await SeedLotAsync(
            context, OutdoorLotCode, DemoAccounts.OutdoorManager.UserId,
            DemoAccounts.OutdoorStaff.Select(s => s.UserId).ToList(), now);
        created += await SeedLotAsync(
            context, ParkingDataSeeder.UndergroundLotCode, DemoAccounts.Manager.UserId,
            DemoAccounts.Staff.Select(s => s.UserId).ToList(), now);
        created += await SeedLotAsync(
            context, ParkingDataSeeder.DiagonalLotCode, DemoAccounts.DiagonalManager.UserId,
            [DemoAccounts.DiagonalStaff.UserId], now);
        return created;
    }

    /// <summary>
    /// Gives the lot its demo manager when it has none and puts the demo staff who work nowhere yet on duty there.
    /// </summary>
    /// <param name="context">The Parking database context.</param>
    /// <param name="lotCode">The demo lot code.</param>
    /// <param name="managerId">The demo manager.</param>
    /// <param name="staffIds">The demo staff of the lot.</param>
    /// <param name="now">Current UTC time.</param>
    /// <returns>The number of staff assignments created.</returns>
    private static async Task<int> SeedLotAsync(
        ParkingDbContext context, string lotCode, Guid managerId, List<Guid> staffIds, DateTimeOffset now)
    {
        var lot = await context.ParkingLots.FirstOrDefaultAsync(l => l.Code == lotCode);
        if (lot is null)
        {
            return 0;
        }

        if (lot.ManagerId is null)
        {
            lot.AssignManager(managerId, managerId);
        }

        var assignedBy = lot.ManagerId ?? managerId;
        var onDuty = await context.StaffAssignments
            .Where(a => a.IsActive && staffIds.Contains(a.StaffUserId))
            .Select(a => a.StaffUserId)
            .ToListAsync();
        var missing = staffIds.Except(onDuty).ToList();
        foreach (var id in missing)
        {
            context.StaffAssignments.Add(StaffAssignment.Create(id, lot.Id, assignedBy, Note, now));
        }

        await context.SaveChangesAsync();
        return missing.Count;
    }
}
