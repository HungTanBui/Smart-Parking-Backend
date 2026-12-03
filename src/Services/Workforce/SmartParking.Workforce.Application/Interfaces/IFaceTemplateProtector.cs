namespace SmartParking.Workforce.Application.Interfaces;

/// <summary>
/// Encrypts face templates and enrollment photos before they reach the database (biometric data – Decree 13/2023).
/// </summary>
public interface IFaceTemplateProtector
{
    /// <summary>False when no encryption key is configured: face enrollment is then unavailable.</summary>
    bool IsConfigured { get; }

    string Protect(string plainText);

    /// <summary>The plain text, or null when the value is not ours / was tampered with / the key changed.</summary>
    string? Unprotect(string protectedText);
}
