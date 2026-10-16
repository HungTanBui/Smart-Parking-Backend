using System.Text.RegularExpressions;

namespace SmartParking.Vehicle.Application.Helpers;

public static class LicensePlateHelper
{
    // Regex for Vietnamese license plates (cars and motorbikes)
    // Examples: 51H-123.45, 51K-889.92, 30A-123.45, 29B-12345, 59-X1 123.45, 43A-99999
    private static readonly Regex PlateRegex = new(
        @"^(\d{2})[- ]?([A-Z]{1,2}\d?)[- ]?(\d{3,5}|\d{3}\.\d{2})$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string Normalize(string? plate)
    {
        if (string.IsNullOrWhiteSpace(plate))
        {
            return string.Empty;
        }

        // Remove all non-alphanumeric characters, convert to uppercase
        return Regex.Replace(plate, @"[^a-zA-Z0-9]", "").ToUpperInvariant();
    }

    public static bool IsValid(string? plate)
    {
        if (string.IsNullOrWhiteSpace(plate))
        {
            return false;
        }

        var trimmed = plate.Trim();
        if (trimmed.Length < 6 || trimmed.Length > 15)
        {
            return false;
        }

        var normalized = Normalize(trimmed);
        if (normalized.Length < 6 || normalized.Length > 11)
        {
            return false;
        }

        // Must start with 2 digits (province code: 11-99)
        if (!char.IsDigit(normalized[0]) || !char.IsDigit(normalized[1]))
        {
            return false;
        }

        // Must have at least one letter for series
        if (!normalized.Any(char.IsLetter))
        {
            return false;
        }

        return PlateRegex.IsMatch(trimmed) || PlateRegex.IsMatch(Format(trimmed));
    }

    public static string Format(string? plate)
    {
        if (string.IsNullOrWhiteSpace(plate))
        {
            return string.Empty;
        }

        var normalized = Normalize(plate);
        if (normalized.Length < 7)
        {
            return plate.Trim().ToUpperInvariant();
        }

        // Standard format for car: 51H12345 -> 51H-123.45, 51K88992 -> 51K-889.92
        // Find index where letter(s) end
        var firstDigitIndex = 0;
        var letterStartIndex = -1;
        var letterEndIndex = -1;

        for (var i = 0; i < normalized.Length; i++)
        {
            if (char.IsLetter(normalized[i]))
            {
                if (letterStartIndex == -1) letterStartIndex = i;
                letterEndIndex = i;
            }
            else if (letterEndIndex != -1 && char.IsDigit(normalized[i]))
            {
                // Number series starts here
                firstDigitIndex = i;
                break;
            }
        }

        if (letterStartIndex != -1 && firstDigitIndex > letterStartIndex)
        {
            var prefix = normalized[..firstDigitIndex]; // e.g. "51H" or "59X1"
            var numberPart = normalized[firstDigitIndex..]; // e.g. "12345" or "88992"

            if (numberPart.Length == 5)
            {
                return $"{prefix}-{numberPart[..3]}.{numberPart[3..]}";
            }
            if (numberPart.Length == 4)
            {
                return $"{prefix}-{numberPart}";
            }
        }

        return plate.Trim().ToUpperInvariant();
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
