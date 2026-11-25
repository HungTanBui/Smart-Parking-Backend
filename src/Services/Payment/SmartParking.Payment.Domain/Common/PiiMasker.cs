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
}
