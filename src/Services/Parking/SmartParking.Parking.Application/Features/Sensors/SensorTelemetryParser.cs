using System.Globalization;
using System.Text;
using System.Text.Json;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Application.Features.Sensors;

/// <summary>
/// Multi-format parser and signal normalizer for IoT parking sensor payloads ("Có xe" / "Trống", boolean, 1/0, distanceCm).
/// </summary>
public static class SensorTelemetryParser
{
    public const string OccupiedLabel = "Có xe";
    public const string AvailableLabel = "Trống";
    public const string UnknownLabel = "Không xác định";

    public const double DefaultOccupancyDistanceThresholdCm = 100.0;

    /// <summary>
    /// Returns the localized Vietnamese occupancy label for an occupied boolean.
    /// </summary>
    public static string ToOccupancyLabel(bool occupied) => occupied ? OccupiedLabel : AvailableLabel;

    /// <summary>
    /// Parses a raw MQTT topic and JSON payload into a normalized <see cref="SensorTelemetryPayload"/>.
    /// </summary>
    public static bool TryParse(
        string topic,
        string payloadJson,
        double occupancyDistanceThresholdCm,
        out SensorTelemetryPayload? payload,
        out string failureReason)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            failureReason = "EMPTY_PAYLOAD";
            return false;
        }

        if (!SensorTopicHelper.TryParseTopic(topic, out var topicLotCode, out var topicSlotCode, out var topicSensorId))
        {
            failureReason = "INVALID_TOPIC";
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(payloadJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                failureReason = "INVALID_PAYLOAD";
                return false;
            }

            var root = doc.RootElement;
            double? distanceCm = TryGetDouble(root, "distanceCm")
                ?? TryGetDouble(root, "distance_cm")
                ?? TryGetDouble(root, "distance");

            var threshold = occupancyDistanceThresholdCm > 0 ? occupancyDistanceThresholdCm : DefaultOccupancyDistanceThresholdCm;
            if (!TryExtractOccupiedFromJson(root, distanceCm, threshold, out var occupied, out failureReason))
            {
                return false;
            }

            var slotCode = TryGetStringIgnoreCase(root, "slotCode");
            if (string.IsNullOrWhiteSpace(slotCode))
            {
                slotCode = topicSlotCode;
            }

            if (string.IsNullOrWhiteSpace(slotCode))
            {
                failureReason = "MISSING_SLOT_CODE";
                return false;
            }

            var lotCode = TryGetStringIgnoreCase(root, "lotCode")
                ?? (string.IsNullOrWhiteSpace(topicLotCode) ? null : topicLotCode);

            Guid? lotId = Guid.TryParse(TryGetStringIgnoreCase(root, "lotId"), out var parsedLotId) && parsedLotId != Guid.Empty
                ? parsedLotId
                : null;

            var normalizedSlotCode = slotCode.Trim().ToUpperInvariant();
            var sensorId = TryGetStringIgnoreCase(root, "sensorId")
                ?? (string.IsNullOrWhiteSpace(topicSensorId) ? $"SNS-{normalizedSlotCode}" : topicSensorId);

            int? batteryPercent = TryGetPropertyIgnoreCase(root, "batteryPercent", out var batEl) &&
                                  batEl.ValueKind == JsonValueKind.Number &&
                                  batEl.TryGetInt32(out var bat)
                ? bat
                : null;

            var plateNumber = TryGetStringIgnoreCase(root, "plateNumber");
            DateTimeOffset? timestamp = DateTimeOffset.TryParse(TryGetStringIgnoreCase(root, "timestamp"), out var parsedTs)
                ? parsedTs
                : null;

            payload = new SensorTelemetryPayload(
                sensorId.Trim(),
                lotCode?.Trim(),
                lotId,
                normalizedSlotCode,
                occupied,
                distanceCm,
                batteryPercent,
                plateNumber,
                timestamp);

            failureReason = string.Empty;
            return true;
        }
        catch (JsonException)
        {
            failureReason = "INVALID_JSON";
            return false;
        }
    }

    /// <summary>
    /// Resolves occupancy from explicit REST API ingestion fields using the same precedence order as MQTT parsing.
    /// </summary>
    public static bool TryResolveSignal(
        bool? occupied,
        string? status,
        double? distanceCm,
        double occupancyDistanceThresholdCm,
        out bool resolvedOccupied,
        out string failureReason)
    {
        if (occupied.HasValue)
        {
            resolvedOccupied = occupied.Value;
            failureReason = string.Empty;
            return true;
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            return TryParseStatusText(status, out resolvedOccupied, out failureReason);
        }

        if (distanceCm.HasValue)
        {
            var threshold = occupancyDistanceThresholdCm > 0 ? occupancyDistanceThresholdCm : DefaultOccupancyDistanceThresholdCm;
            return TryInferFromDistance(distanceCm.Value, threshold, out resolvedOccupied, out failureReason);
        }

        resolvedOccupied = false;
        failureReason = "MISSING_SIGNAL";
        return false;
    }

    private static bool TryExtractOccupiedFromJson(
        JsonElement root,
        double? distanceCm,
        double threshold,
        out bool occupied,
        out string failureReason)
    {
        if (TryGetExplicitOccupiedElement(root, out var occEl))
        {
            if (TryParseOccupiedElement(occEl, out occupied))
            {
                failureReason = string.Empty;
                return true;
            }

            failureReason = "INVALID_OCCUPIED_VALUE";
            return false;
        }

        if (TryGetStatusElement(root, out var statusEl))
        {
            return TryParseStatusElement(statusEl, out occupied, out failureReason);
        }

        if (distanceCm.HasValue)
        {
            return TryInferFromDistance(distanceCm.Value, threshold, out occupied, out failureReason);
        }

        occupied = false;
        failureReason = "MISSING_SIGNAL";
        return false;
    }

    private static bool TryGetExplicitOccupiedElement(JsonElement root, out JsonElement element) =>
        TryGetPropertyIgnoreCase(root, "occupied", out element) ||
        TryGetPropertyIgnoreCase(root, "isOccupied", out element);

    private static bool TryGetStatusElement(JsonElement root, out JsonElement element) =>
        TryGetPropertyIgnoreCase(root, "status", out element) ||
        TryGetPropertyIgnoreCase(root, "state", out element);

    private static bool TryParseOccupiedElement(JsonElement element, out bool occupied)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.True:
                occupied = true;
                return true;
            case JsonValueKind.False:
                occupied = false;
                return true;
            case JsonValueKind.Number when element.TryGetInt32(out var num) && num is 0 or 1:
                occupied = num == 1;
                return true;
            case JsonValueKind.String:
                var normalized = NormalizeCompactToken(element.GetString());
                if (normalized is "true" or "1" or "coxe")
                {
                    occupied = true;
                    return true;
                }

                if (normalized is "false" or "0" or "trong")
                {
                    occupied = false;
                    return true;
                }

                break;
        }

        occupied = false;
        return false;
    }

    private static bool TryParseStatusElement(JsonElement element, out bool occupied, out string failureReason)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var numericStatus))
        {
            return TryParseStatusNumber(numericStatus, out occupied, out failureReason);
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            return TryParseStatusText(element.GetString(), out occupied, out failureReason);
        }

        occupied = false;
        failureReason = "INVALID_STATUS_VALUE";
        return false;
    }

    private static bool TryParseStatusNumber(int statusNumber, out bool occupied, out string failureReason)
    {
        switch (statusNumber)
        {
            case 0:
                occupied = false;
                failureReason = string.Empty;
                return true;
            case 1 or 2:
                occupied = true;
                failureReason = string.Empty;
                return true;
            case 3 or 4:
                occupied = false;
                failureReason = "UNSUPPORTED_SENSOR_STATUS";
                return false;
            default:
                occupied = false;
                failureReason = "INVALID_STATUS_VALUE";
                return false;
        }
    }

    private static bool TryParseStatusText(string? rawStatus, out bool occupied, out string failureReason)
    {
        var token = NormalizeCompactToken(rawStatus);
        switch (token)
        {
            case "coxe" or "occupied" or "busy" or "true" or "1" or "2":
                occupied = true;
                failureReason = string.Empty;
                return true;
            case "trong" or "available" or "empty" or "free" or "false" or "0":
                occupied = false;
                failureReason = string.Empty;
                return true;
            case "reserved" or "maintenance" or "unavailable" or "3" or "4":
                occupied = false;
                failureReason = "UNSUPPORTED_SENSOR_STATUS";
                return false;
            default:
                occupied = false;
                failureReason = "INVALID_STATUS_VALUE";
                return false;
        }
    }

    private static bool TryInferFromDistance(double distanceCm, double threshold, out bool occupied, out string failureReason)
    {
        if (double.IsNaN(distanceCm) || double.IsInfinity(distanceCm) || distanceCm < 0)
        {
            occupied = false;
            failureReason = "INVALID_DISTANCE_CM";
            return false;
        }

        occupied = distanceCm < threshold;
        failureReason = string.Empty;
        return true;
    }

    private static string NormalizeCompactToken(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var decomposed = input.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var mapped = ch switch
            {
                'đ' or 'Đ' => 'd',
                _ => char.ToLowerInvariant(ch)
            };

            if (char.IsLetterOrDigit(mapped))
            {
                sb.Append(mapped);
            }
        }

        return sb.ToString();
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string propertyName, out JsonElement value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (prop.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? TryGetStringIgnoreCase(JsonElement obj, string propertyName)
    {
        if (!TryGetPropertyIgnoreCase(obj, propertyName, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static double? TryGetDouble(JsonElement obj, string propertyName)
    {
        if (TryGetPropertyIgnoreCase(obj, propertyName, out var element) &&
            element.ValueKind == JsonValueKind.Number &&
            element.TryGetDouble(out var val))
        {
            return val;
        }

        return null;
    }
}

/// <summary>
/// Thread-safe bounded ring buffer retaining up to 50 recent sensor telemetry processing events.
/// </summary>
public sealed class InMemorySensorTelemetryFeed : ISensorTelemetryFeed
{
    public const int MaxCapacity = 50;

    private readonly object _sync = new();
    private readonly LinkedList<SensorTelemetryEventLogDto> _entries = new();

    /// <inheritdoc />
    public void Record(SensorTelemetryEventLogDto entry)
    {
        lock (_sync)
        {
            _entries.AddFirst(entry);
            while (_entries.Count > MaxCapacity)
            {
                _entries.RemoveLast();
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<SensorTelemetryEventLogDto> GetRecent(
        IReadOnlySet<Guid>? allowedLotIds = null,
        IReadOnlySet<string>? allowedLotCodes = null,
        Guid? filterLotId = null,
        string? filterLotCode = null,
        int limit = 20)
    {
        var clampedLimit = Math.Clamp(limit <= 0 ? 20 : limit, 1, MaxCapacity);
        List<SensorTelemetryEventLogDto> snapshot;
        lock (_sync)
        {
            snapshot = new List<SensorTelemetryEventLogDto>(_entries.Count);
            foreach (var item in _entries)
            {
                snapshot.Add(item);
            }
        }

        var results = new List<SensorTelemetryEventLogDto>(Math.Min(clampedLimit, snapshot.Count));
        foreach (var item in snapshot)
        {
            if (allowedLotIds != null && allowedLotCodes != null && !IsAllowedLot(item, allowedLotIds, allowedLotCodes))
            {
                continue;
            }

            if ((filterLotId.HasValue || !string.IsNullOrWhiteSpace(filterLotCode)) &&
                !MatchesLotFilter(item, filterLotId, filterLotCode))
            {
                continue;
            }

            results.Add(item);
            if (results.Count >= clampedLimit)
            {
                break;
            }
        }

        return results;
    }

    private static bool IsAllowedLot(
        SensorTelemetryEventLogDto item,
        IReadOnlySet<Guid> allowedLotIds,
        IReadOnlySet<string> allowedLotCodes) =>
        (item.LotId.HasValue && allowedLotIds.Contains(item.LotId.Value)) ||
        (!string.IsNullOrWhiteSpace(item.LotCode) && allowedLotCodes.Contains(item.LotCode));

    private static bool MatchesLotFilter(SensorTelemetryEventLogDto item, Guid? filterLotId, string? filterLotCode)
    {
        if (filterLotId.HasValue && item.LotId == filterLotId.Value)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(filterLotCode) &&
               !string.IsNullOrWhiteSpace(item.LotCode) &&
               item.LotCode.Equals(filterLotCode.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
