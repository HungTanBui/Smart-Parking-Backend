using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

/// <summary>
/// Stores a tariff's peak schedule as a small JSON array in one column. Versions are append-only, so the list is never
/// queried by its contents and a separate table would add joins for nothing.
/// Format: <c>[{"start":"07:00","end":"09:00","days":[1,2,3,4,5],"multiplier":1.2}]</c> (days: 1 = Monday … 7 = Sunday).
/// </summary>
internal static class PeakWindowsJsonConverter
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>JSON shape of one stored window.</summary>
    /// <param name="Start">Local start "HH:mm".</param>
    /// <param name="End">Local end "HH:mm".</param>
    /// <param name="Days">ISO days (1 = Monday … 7 = Sunday).</param>
    /// <param name="Multiplier">Own multiplier; null = shared peak multiplier.</param>
    private sealed record StoredWindow(string Start, string End, int[] Days, decimal? Multiplier);

    /// <summary>Converter between the schedule and its JSON text ("[]" = no peak hours).</summary>
    public static readonly ValueConverter<IReadOnlyList<PeakWindow>, string> Converter = new(
        windows => Serialize(windows),
        json => Deserialize(json));

    /// <summary>Compares schedules by content so EF detects changes and snapshots correctly.</summary>
    public static readonly ValueComparer<IReadOnlyList<PeakWindow>> Comparer = new(
        (a, b) => ReferenceEquals(a, b) || (a != null && b != null && a.SequenceEqual(b)),
        windows => windows.Aggregate(17, (hash, w) => HashCode.Combine(hash, w)),
        windows => windows.ToList());

    /// <summary>Writes the schedule as JSON with "HH:mm" times and ISO days.</summary>
    /// <param name="windows">Schedule.</param>
    /// <returns>The JSON text.</returns>
    private static string Serialize(IReadOnlyList<PeakWindow> windows) =>
        JsonSerializer.Serialize(
            windows.Select(w => new StoredWindow(
                w.Start.ToString("HH:mm"),
                w.End.ToString("HH:mm"),
                PeakWindow.ToIsoDays(w.Days).ToArray(),
                w.Multiplier)),
            Options);

    /// <summary>Reads a schedule written by <see cref="Serialize"/>.</summary>
    /// <param name="json">Stored JSON.</param>
    /// <returns>The schedule.</returns>
    /// <exception cref="InvalidOperationException">The column is empty, which the NOT NULL migration rules out.</exception>
    private static IReadOnlyList<PeakWindow> Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            // A silent empty schedule would drop every peak price; fail loudly instead
            throw new InvalidOperationException("LotPricingPolicies.PeakWindowsJson is empty; run migration FillLegacyPeakWindows.");
        }

        var stored = JsonSerializer.Deserialize<List<StoredWindow>>(json, Options) ?? [];
        return stored
            .Select(w => new PeakWindow(TimeOnly.Parse(w.Start), TimeOnly.Parse(w.End), PeakWindow.FromIsoDays(w.Days), w.Multiplier))
            .ToList();
    }
}
