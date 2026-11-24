namespace SmartParking.Session.Domain.ValueObjects;

/// <summary>
/// The ticket number handed to a walk-in driver is the session code (SES-yyyyMMdd-XXXXXX). At the exit the staff may
/// type the whole code or only its last six characters, in any case and with or without spaces.
/// </summary>
public static class SessionTicketNumber
{
    /// <summary>Length of the short form: the random part at the end of the session code.</summary>
    public const int ShortLength = 6;

    /// <summary>Prefix of every session code.</summary>
    public const string Prefix = "SES-";

    /// <summary>
    /// Cleans what the staff typed: trims, removes spaces and upper-cases it.
    /// </summary>
    /// <param name="input">The typed ticket number.</param>
    /// <returns>The cleaned number, or an empty string when nothing usable was typed.</returns>
    public static string Normalize(string? input) =>
        string.IsNullOrWhiteSpace(input) ? string.Empty : new string(input.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    /// <summary>
    /// Tells whether a cleaned number is the short form (the last six letters or digits of a session code).
    /// </summary>
    /// <param name="normalized">The cleaned number from <see cref="Normalize"/>.</param>
    /// <returns>True for the short form.</returns>
    public static bool IsShort(string normalized) =>
        normalized.Length == ShortLength && normalized.All(char.IsLetterOrDigit);

    /// <summary>
    /// Tells whether a cleaned number can be a full session code.
    /// </summary>
    /// <param name="normalized">The cleaned number from <see cref="Normalize"/>.</param>
    /// <returns>True when it starts with the prefix and is not longer than a session code.</returns>
    public static bool IsFull(string normalized) =>
        normalized.StartsWith(Prefix, StringComparison.Ordinal) && normalized.Length is > 4 and <= 32;
}
