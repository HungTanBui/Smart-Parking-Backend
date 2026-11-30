namespace SmartParking.Shared.Contracts.Auditing;

/// <summary>Masks personal data before it reaches audit rows or operational logs.</summary>
public static class PiiMask
{
    public static string? Email(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return email;
        var at = email.IndexOf('@');
        if (at <= 0) return Keep(email, 1, 0);
        return email[0] + "***" + email[at..];
    }

    /// <summary>
    /// Masks a phone number keeping only the first 2 and last 2 characters.
    /// </summary>
    /// <param name="phone">The phone number to mask.</param>
    /// <returns>The masked phone number, or the original value when null or whitespace.</returns>
    public static string? Phone(string? phone) => Keep(phone, 2, 2);

    /// <summary>
    /// Masks a license plate keeping only the first 3 and last 2 characters.
    /// </summary>
    /// <param name="plate">The license plate to mask.</param>
    /// <returns>The masked license plate, or the original value when null or whitespace.</returns>
    public static string? Plate(string? plate) => Keep(plate, 3, 2);

    private static string? Keep(string? value, int head, int tail)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var v = value.Trim();
        if (v.Length <= head + tail) return new string('*', v.Length);
        return v[..head] + new string('*', v.Length - head - tail) + v[^tail..];
    }
}
