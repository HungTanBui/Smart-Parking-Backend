namespace SmartParking.Payment.Domain.Common;

/// <summary>
/// Masks sensitive personal identification numbers before writing to logs or audit trails.
/// </summary>
public static class PiiMasker
{
    /// <summary>
    /// Masks a Vietnamese Citizen ID (CCCD), retaining at most the last 4 digits.
    /// </summary>
    /// <param name="citizenId">Raw 12-digit CCCD or null.</param>
    /// <returns>Masked string (e.g. <c>********1234</c>) or null when empty.</returns>
    public static string? MaskCitizenId(string? citizenId)
    {
        if (string.IsNullOrWhiteSpace(citizenId))
        {
            return null;
        }

        var trimmed = citizenId.Trim();
        if (trimmed.Length <= 4)
        {
            return new string('*', trimmed.Length);
        }

        return new string('*', trimmed.Length - 4) + trimmed[^4..];
    }

    /// <summary>
    /// Masks a bank account number, retaining at most the last 4 digits with a fixed <c>****</c> prefix.
    /// </summary>
    /// <param name="accountNumber">Raw bank account number or null.</param>
    /// <returns>Masked string (e.g. <c>****5678</c>), or null when null or whitespace.</returns>
    public static string? MaskBankAccountNumber(string? accountNumber)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
        {
            return null;
        }

        var value = accountNumber.Trim();
        return value.Length <= 4 ? new string('*', value.Length) : "****" + value[^4..];
    }

    /// <summary>
    /// Masks a phone number, keeping only the first 3 and last 3 digits.
    /// </summary>
    /// <param name="phone">Raw phone number or null.</param>
    /// <returns>Masked string (e.g. <c>091****678</c>), or empty string when blank.</returns>
    public static string MaskPhoneNumber(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        var trimmed = phone.Trim();
        if (trimmed.Length < 7)
        {
            return new string('*', trimmed.Length);
        }

        var prefix = trimmed[..3];
        var suffix = trimmed[^3..];
        var mask = new string('*', Math.Max(0, trimmed.Length - 6));
        return $"{prefix}{mask}{suffix}";
    }
}
