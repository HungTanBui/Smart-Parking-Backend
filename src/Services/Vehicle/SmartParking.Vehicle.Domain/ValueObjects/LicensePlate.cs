using System.Text;
using System.Text.RegularExpressions;
using SmartParking.Vehicle.Domain.Constants;

namespace SmartParking.Vehicle.Domain.ValueObjects;

/// <summary>
/// Vietnamese license plate (BR-VEH-02 / LC-04).
/// Stored and compared in normalized form ("51H-123.45" -> "51H12345");
/// one-line and two-line plates normalize to the same value.
/// </summary>
public sealed record LicensePlate
{
    // CAR plates only (OR-LOT-10 / CON-03): province (2 digits) + series (1-2 letters) + 4-5 digits.
    // Motorbike plates have a digit in the series ("59-X1 123.45") and are rejected for now.
    private static readonly Regex PlatePattern = new(
        @"^(\d{2})([A-Z]{1,2})(\d{4,5})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    // Special plates (diplomatic NG, foreign organizations NN, international QT) are out of scope
    private static readonly HashSet<string> SpecialSeries = new(StringComparer.Ordinal) { "NG", "NN", "QT" };

    public string Value { get; }
    public string Display { get; }

    private LicensePlate(string value, string display)
    {
        Value = value;
        Display = display;
    }

    /// <summary>Trim, upper-case and drop whitespace/line breaks, '-' and '.'.</summary>
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var builder = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (char.IsWhiteSpace(ch) || ch == '-' || ch == '.')
                continue;
            builder.Append(char.ToUpperInvariant(ch));
        }

        return builder.ToString();
    }

    public static bool TryCreate(string? input, out LicensePlate? plate)
    {
        plate = null;
        var normalized = Normalize(input);

        var match = PlatePattern.Match(normalized);
        if (!match.Success)
            return false;

        var province = int.Parse(match.Groups[1].Value);
        if (!ProvinceCodes.IsValid(province))
            return false;

        if (SpecialSeries.Contains(match.Groups[2].Value))
            return false;

        plate = new LicensePlate(normalized, BuildDisplay(match));
        return true;
    }

    public static bool IsValid(string? input) => TryCreate(input, out _);

    /// <summary>Rebuilds a plate from a value already stored in normalized form.</summary>
    public static LicensePlate FromNormalized(string normalized)
    {
        if (!TryCreate(normalized, out var plate))
            throw new ArgumentException($"'{normalized}' is not a valid normalized license plate.", nameof(normalized));
        return plate!;
    }

    private static string BuildDisplay(Match match)
    {
        var prefix = match.Groups[1].Value + match.Groups[2].Value;
        var digits = match.Groups[3].Value;

        // 5 digits -> 51H-123.45, 4 digits -> 51H-1234
        return digits.Length == 5
            ? $"{prefix}-{digits[..3]}.{digits[3..]}"
            : $"{prefix}-{digits}";
    }

    public override string ToString() => Value;
}
