using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SmartParking.Parking.Application.Common.Text;

public static partial class TextNormalizer
{
    public const int MaxCodeLength = 50;
    private const string FallbackCode = "bai-do";

    /// <summary>Trims and collapses inner whitespace ("  Bãi   A " -> "Bãi A"). Null stays null.</summary>
    public static string? CollapseSpaces(string? value) =>
        value == null ? null : MultipleSpaces().Replace(value.Trim(), " ");

    /// <summary>
    /// Builds a lot code from a name: no accents, lower case, hyphens ("Bãi xe Đà Nẵng" -> "bai-xe-da-nang").
    /// </summary>
    public static string Slugify(string? value)
    {
        var text = RemoveDiacritics(value ?? string.Empty).ToLowerInvariant();
        var slug = NonSlugChars().Replace(text, "-").Trim('-');

        if (slug.Length > MaxCodeLength)
        {
            slug = slug[..MaxCodeLength].TrimEnd('-');
        }

        return slug.Length >= 3 ? slug : FallbackCode;
    }

    /// <summary>Removes Vietnamese accents, including đ/Đ which Unicode does not decompose.</summary>
    public static string RemoveDiacritics(string value)
    {
        var decomposed = value.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Normalizes a Vietnamese phone number to the "0xxxxxxxxx" form, or returns null when it is not valid
    /// (mobile 03/05/07/08/09 + 8 digits, landline 02 + 9 digits; "+84"/"84" prefix and spaces, dots, dashes allowed).
    /// </summary>
    public static string? NormalizePhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = PhoneSeparators().Replace(value.Trim(), string.Empty);
        if (digits.StartsWith("+84"))
        {
            digits = "0" + digits[3..];
        }
        else if (digits.StartsWith("84") && digits.Length >= 11)
        {
            digits = "0" + digits[2..];
        }

        return VietnamesePhone().IsMatch(digits) ? digits : null;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultipleSpaces();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugChars();

    [GeneratedRegex(@"[\s.\-()]")]
    private static partial Regex PhoneSeparators();

    [GeneratedRegex(@"^0(2\d{9}|[35789]\d{8})$")]
    private static partial Regex VietnamesePhone();
}
