using System.Text;
using SmartParking.Payment.Application.Common.Interfaces;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Converts numeric VND amounts into formal Vietnamese words for invoices and receipts.
/// </summary>
public class VietnameseNumberToWordsConverter : INumberToWordsConverter
{
    private static readonly string[] Digits =
        ["không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín"];

    public string ConvertToVietnameseWords(decimal amount)
    {
        if (amount == 0)
        {
            return "Không đồng chẵn.";
        }

        var isNegative = amount < 0;
        var absAmount = Math.Abs(Math.Round(amount));

        if (absAmount > 999_999_999_999_999m)
        {
            return $"{amount:N0} đồng.";
        }

        var number = (long)absAmount;
        var parts = new List<string>();

        // Billions, Millions, Thousands, Units (groups of 3 digits)
        string[] units = ["", "nghìn", "triệu", "tỷ", "nghìn tỷ", "triệu tỷ"];
        int unitIndex = 0;

        while (number > 0)
        {
            int group = (int)(number % 1000);
            if (group > 0)
            {
                var groupText = ReadGroupOfThree(group, number >= 1000);
                var unit = units[unitIndex];
                var part = string.IsNullOrWhiteSpace(unit) ? groupText : $"{groupText} {unit}";
                parts.Insert(0, part);
            }
            number /= 1000;
            unitIndex++;
        }

        var result = string.Join(" ", parts).Trim();

        // Capitalize first character
        if (result.Length > 0)
        {
            result = char.ToUpper(result[0]) + result[1..];
        }

        if (isNegative)
        {
            result = "Âm " + char.ToLower(result[0]) + result[1..];
        }

        return $"{result} đồng chẵn.";
    }

    private static string ReadGroupOfThree(int number, bool hasHigherDigits)
    {
        int hundreds = number / 100;
        int tens = (number % 100) / 10;
        int units = number % 10;

        var sb = new StringBuilder();

        if (hundreds > 0 || hasHigherDigits)
        {
            sb.Append($"{Digits[hundreds]} trăm");
        }

        if (tens > 1)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append($"{Digits[tens]} mươi");

            if (units == 1)
            {
                sb.Append(" mốt");
            }
            else if (units == 4)
            {
                sb.Append(" tư");
            }
            else if (units == 5)
            {
                sb.Append(" lăm");
            }
            else if (units > 0)
            {
                sb.Append($" {Digits[units]}");
            }
        }
        else if (tens == 1)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append("mười");

            if (units == 5)
            {
                sb.Append(" lăm");
            }
            else if (units > 0)
            {
                sb.Append($" {Digits[units]}");
            }
        }
        else // tens == 0
        {
            if (units > 0)
            {
                if (sb.Length > 0)
                {
                    sb.Append($" linh {Digits[units]}");
                }
                else
                {
                    sb.Append(Digits[units]);
                }
            }
        }

        return sb.ToString().Trim();
    }
}

