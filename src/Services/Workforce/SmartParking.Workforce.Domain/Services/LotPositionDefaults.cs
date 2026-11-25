using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Services;

/// <summary>
/// Starting duty positions of a lot, created the first time the lot's positions are needed.
/// </summary>
public static class LotPositionDefaults
{
    /// <summary>Positions for a lot without its own list.</summary>
    public static readonly IReadOnlyList<string> DefaultPositions = ["Cổng vào", "Cổng ra", "Trực quầy", "Tuần tra bãi"];

    /// <summary>Lists for the seeded lots, by lot code.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> PositionsByLotCode =
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["bai-xe-nguyen-hue"] = ["Cổng vào", "Cổng ra", "Trực quầy", "Tuần tra các tầng"],
            ["lot-outdoor"] = ["Cổng vào", "Cổng ra", "Trực quầy", "Tuần tra bãi"],
            ["lot-underground"] = ["Cổng vào", "Cổng ra", "Trực quầy", "Tuần tra tầng B1", "Tuần tra tầng B2", "Khu sạc EV"],
        };

    /// <summary>
    /// Gets the starting position names of a lot.
    /// </summary>
    /// <param name="lotCode">The lot code; null or unknown gives the default list.</param>
    /// <returns>The position names in display order.</returns>
    public static IReadOnlyList<string> PositionsFor(string? lotCode) =>
        lotCode != null && PositionsByLotCode.TryGetValue(lotCode, out var names) ? names : DefaultPositions;

    /// <summary>
    /// Creates the starting positions of a lot (sort order 10, 20, 30…).
    /// </summary>
    /// <param name="lotId">The lot id.</param>
    /// <param name="lotCode">The lot code.</param>
    /// <param name="createdAt">Creation time.</param>
    /// <returns>The new positions, not yet saved.</returns>
    public static IReadOnlyList<LotPosition> Create(Guid lotId, string? lotCode, DateTimeOffset createdAt) =>
        PositionsFor(lotCode).Select((name, i) => LotPosition.Create(lotId, name, (i + 1) * 10, createdAt)).ToList();
}
