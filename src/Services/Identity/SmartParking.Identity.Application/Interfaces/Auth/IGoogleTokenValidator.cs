namespace SmartParking.Identity.Application.Interfaces.Auth;

/// <summary>
/// Library-neutral view of a verified Google ID token payload.
/// </summary>
public record GoogleUserInfo(
    string Subject,
    string Email,
    bool EmailVerified,
    string? Name,
    string? Picture
);

public interface IGoogleTokenValidator
{
    /// <summary>
    /// Validates a Google ID token (signature, issuer, expiry, audience).
    /// Throws InvalidOperationException with a user-facing message when the token is invalid.
    /// </summary>
    Task<GoogleUserInfo> ValidateAsync(string idToken, CancellationToken cancellationToken = default);
}
