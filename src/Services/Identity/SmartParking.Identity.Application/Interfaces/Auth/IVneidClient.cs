namespace SmartParking.Identity.Application.Interfaces.Auth;

/// <summary>
/// Library-neutral view of a verified VNeID ID token. The citizen ID number is never part of it.
/// </summary>
public record VneidUserInfo(
    string Subject,
    string FullName,
    string? PhoneNumber,
    string? Email,
    string? Birthdate
);

public interface IVneidClient
{
    /// <summary>
    /// Exchanges an OpenID Connect authorization code (with PKCE) for a verified ID token.
    /// Throws InvalidOperationException with a user-facing message when the exchange or the token is invalid.
    /// </summary>
    Task<VneidUserInfo> ExchangeCodeAsync(
        string code,
        string codeVerifier,
        string redirectUri,
        string nonce,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Keeps a verified VNeID identity for a few minutes while a new user types the email VNeID did not provide.
/// </summary>
public interface IVneidPendingStore
{
    Task<string> SaveAsync(VneidUserInfo info, CancellationToken cancellationToken = default);
    Task<VneidUserInfo?> TakeAsync(string ticket, CancellationToken cancellationToken = default);
}
