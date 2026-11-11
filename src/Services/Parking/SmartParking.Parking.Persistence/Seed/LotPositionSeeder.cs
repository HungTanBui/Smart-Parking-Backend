using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Seed;

/// <summary>
/// Gives every parking lot that has no duty positions yet a starting list, so managers can assign shifts right away.
/// Lots that already have positions (even deactivated ones) are never touched; managers edit them in the app.
/// </summary>
public static class LotPositionSeeder
{
    /// <summary>Positions for lots without a specific list.</summary>
    public static readonly IReadOnlyList<string> DefaultPositions = ["Cổng vào", "Cổng ra", "Trực quầy", "Tuần tra bãi"];

    /// <summary>Starting positions of the lots that exist today, by lot code.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> PositionsByLotCode =
        new Dictionary<string, IReadOnlyList<string>>
        {
            [ParkingDataSeeder.SeedLotCode] = ["Cổng vào", "Cổng ra", "Trực quầy", "Tuần tra các tầng"],
            ["lot-outdoor"] = ["Cổng vào", "Cổng ra", "Trực quầy", "Tuần tra bãi"],
            [ParkingDataSeeder.UndergroundLotCode] =
                ["Cổng vào", "Cổng ra", "Trực quầy", "Tuần tra tầng B1", "Tuần tra tầng B2", "Khu sạc EV"]
        };

    /// <summary>Starting positions for a lot code.</summary>
    /// <param name="lotCode">The parking lot code.</param>
    /// <returns>The position names in display order.</returns>
    public static IReadOnlyList<string> PositionsFor(string? lotCode) =>
        lotCode != null && PositionsByLotCode.TryGetValue(lotCode, out var names) ? names : DefaultPositions;

    /// <summary>Adds the starting positions to every lot that has none.</summary>
    /// <param name="context">The parking database context.</param>
    /// <param name="now">The creation timestamp.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task SeedAsync(ParkingDbContext context, DateTimeOffset now)
    {
        var lotsWithPositions = context.LotPositions.Select(p => p.ParkingLotId);
        var lots = await context.ParkingLots
            .Where(l => !lotsWithPositions.Contains(l.Id))
            .Select(l => new { l.Id, l.Code })
            .ToListAsync();
        if (lots.Count == 0)
        {
            return;
        }

        foreach (var lot in lots)
        {
            var names = PositionsFor(lot.Code);
            for (var i = 0; i < names.Count; i++)
            {
                context.LotPositions.Add(LotPosition.Create(lot.Id, names[i], (i + 1) * 10, now));
            }
        }

        await context.SaveChangesAsync();
    }
}
