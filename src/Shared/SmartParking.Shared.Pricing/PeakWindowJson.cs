using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SmartParking.Shared.Pricing;

/// <summary>
/// The single JSON form of a schedule snapshot (Session's <c>PeakWindowsJson</c> column):
/// <c>[{"start":"17:00","end":"19:00","days":[1,2,3,4,5],"multiplier":1.2}]</c> – camelCase, ISO days, invariant culture.
/// </summary>
public static class PeakWindowJson
{
    /// <summary>
    /// Most windows read back from a snapshot (SEC-SEG-05). Keep equal to Parking PeakWindow.MaxWindows, which already
    /// caps what can be saved; the reader caps again because fee cost grows with minutes x windows.
    /// </summary>
    public const int MaxWindows = 10;

    /// <summary>
    /// Writes the windows as JSON.
    /// </summary>
    /// <param name="windows">Windows to store.</param>
    /// <returns>The JSON text; "[]" for no window.</returns>
    public static string Serialize(IReadOnlyList<PeakWindowSpec> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            foreach (var w in windows)
            {
                writer.WriteStartObject();
                writer.WriteString("start", w.Start.ToString("HH:mm", CultureInfo.InvariantCulture));
                writer.WriteString("end", w.End.ToString("HH:mm", CultureInfo.InvariantCulture));
                writer.WriteStartArray("days");
                foreach (var day in w.IsoDays)
                {
                    writer.WriteNumberValue(day);
                }

                writer.WriteEndArray();
                // Dividing by 1.000…m drops trailing zeros, so 1.20m is stored as 1.2
                writer.WriteNumber("multiplier", w.Multiplier / 1.000000000000000000000000000000000m);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Reads <see cref="Serialize"/> output. Invalid or null items are skipped and at most <see cref="MaxWindows"/>
    /// valid windows are kept; unreadable text gives an empty list.
    /// </summary>
    /// <param name="json">Stored text.</param>
    /// <returns>The windows; never throws.</returns>
    public static IReadOnlyList<PeakWindowSpec> Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var result = new List<PeakWindowSpec>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (TryRead(item, out var spec))
                {
                    result.Add(spec!);
                    if (result.Count == MaxWindows)
                    {
                        break;
                    }
                }
            }

            return result;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            // Callers have a non-NULL column here, so a damaged snapshot reads as "no window" ([]), never as the old rule
            return [];
        }
    }

    /// <summary>
    /// Reads one stored window.
    /// </summary>
    /// <param name="item">JSON element of the window.</param>
    /// <param name="spec">The window, or null when the item is not usable.</param>
    /// <returns>True when the item is a valid window.</returns>
    private static bool TryRead(JsonElement item, out PeakWindowSpec? spec)
    {
        spec = null;
        if (item.ValueKind != JsonValueKind.Object
            || !item.TryGetProperty("start", out var start) || start.ValueKind != JsonValueKind.String
            || !item.TryGetProperty("end", out var end) || end.ValueKind != JsonValueKind.String
            || !item.TryGetProperty("days", out var days) || days.ValueKind != JsonValueKind.Array
            || !item.TryGetProperty("multiplier", out var multiplier) || multiplier.ValueKind != JsonValueKind.Number
            || !multiplier.TryGetDecimal(out var value))
        {
            return false;
        }

        var isoDays = new List<int>();
        foreach (var day in days.EnumerateArray())
        {
            if (day.ValueKind == JsonValueKind.Number && day.TryGetInt32(out var d))
            {
                isoDays.Add(d);
            }
        }

        return PeakWindowSpec.TryCreate(start.GetString(), end.GetString(), isoDays, value, out spec);
    }
}
