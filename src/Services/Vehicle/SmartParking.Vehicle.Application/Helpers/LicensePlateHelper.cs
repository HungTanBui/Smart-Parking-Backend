using SmartParking.Vehicle.Domain.ValueObjects;

namespace SmartParking.Vehicle.Application.Helpers;

/// <summary>
/// Kept for existing callers (handlers, OCR, gRPC). Validation, normalization and display
/// formatting now go through the <see cref="LicensePlate"/> value object (LC-04 / BR-VEH-02):
/// LicensePlate.Value maps to Vehicle.NormalizedLicensePlate, LicensePlate.Display to Vehicle.LicensePlate.
/// </summary>
public static class LicensePlateHelper
{
    /// <summary>Trim, upper-case and drop whitespace/line breaks, '-' and '.' ("51h-123.45" -> "51H12345").</summary>
    public static string Normalize(string? plate) => LicensePlate.Normalize(plate);

    public static bool IsValid(string? plate) => LicensePlate.IsValid(plate);

    /// <summary>Display form ("51H12345" -> "51H-123.45"); unchanged (trimmed, upper-case) when not a valid plate.</summary>
    public static string Format(string? plate)
    {
        if (string.IsNullOrWhiteSpace(plate))
        {
            return string.Empty;
        }

        return LicensePlate.TryCreate(plate, out var parsed)
            ? parsed!.Display
            : plate.Trim().ToUpperInvariant();
    }

    public static string GenerateVehicleCode(string licensePlate)
    {
        var normalized = Normalize(licensePlate).ToLowerInvariant();
        if (normalized.Length >= 7)
        {
            // e.g. "51h12345" -> "veh-51h-12345"
            // Split prefix (e.g. 51h) and number (12345)
            var letterIndex = -1;
            for (var i = 0; i < normalized.Length; i++)
            {
                if (char.IsLetter(normalized[i]))
                {
                    letterIndex = i;
                }
                else if (letterIndex != -1 && char.IsDigit(normalized[i]))
                {
                    var prefix = normalized[..i];
                    var num = normalized[i..];
                    return $"veh-{prefix}-{num}";
                }
            }
        }

        return $"veh-{normalized}";
    }
}
