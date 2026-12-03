using System.Text.RegularExpressions;

namespace SmartParking.Session.Domain.ValueObjects;

public static partial class LicensePlateNormalizer
{
    [GeneratedRegex(@"[^A-Z0-9]", RegexOptions.Compiled)]
    private static partial Regex NonAlphanumericRegex();

    public static string Normalize(string? plate)
    {
        if (string.IsNullOrWhiteSpace(plate))
        {
            return string.Empty;
        }

        return NonAlphanumericRegex().Replace(plate.Trim().ToUpperInvariant(), string.Empty);
    }

    public static string FormatDisplay(string? plate)
    {
        if (string.IsNullOrWhiteSpace(plate))
        {
            return string.Empty;
        }

        var trimmed = plate.Trim().ToUpperInvariant();
        if (trimmed.Contains('-'))
        {
            return trimmed;
        }

        var norm = Normalize(trimmed);
        if (norm.Length == 8 && char.IsDigit(norm[0]) && char.IsDigit(norm[1]) && char.IsLetter(norm[2]))
        {
            // e.g. 51K88299 -> 51K-882.99
            return $"{norm[..3]}-{norm[3..6]}.{norm[6..8]}";
        }

        if (norm.Length == 7 && char.IsDigit(norm[0]) && char.IsDigit(norm[1]) && char.IsLetter(norm[2]))
        {
            // e.g. 30A1234 -> 30A-1234
            return $"{norm[..3]}-{norm[3..]}";
        }

        return trimmed;
    }
}
