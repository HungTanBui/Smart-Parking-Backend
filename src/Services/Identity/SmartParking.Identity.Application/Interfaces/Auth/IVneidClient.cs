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
/// A verified VNeID identity waiting for the new user to set up and verify an email (VNeID provides none).
/// </summary>
public record VneidPendingLogin(
    VneidUserInfo Info,
    string? Email = null,
    string? EmailCode = null,
    DateTimeOffset? CodeExpiresAt = null,
    DateTimeOffset? CodeSentAt = null
)
{
    /// <summary>A ticket lives this long from creation or from the latest code sent.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
}

public interface IVneidPendingStore
{
    /// <summary>Stores a pending login for a few minutes and returns its random ticket.</summary>
    Task<string> CreateAsync(VneidUserInfo info, CancellationToken cancellationToken = default);
    Task<VneidPendingLogin?> GetAsync(string ticket, CancellationToken cancellationToken = default);
    /// <summary>Saves the pending login and restarts its lifetime.</summary>
    Task ExtendAsync(string ticket, VneidPendingLogin pending, CancellationToken cancellationToken = default);
    /// <summary>Atomically adds one to a per-ticket counter and returns the new value (parallel calls never share a value).</summary>
    Task<long> IncrementAsync(string ticket, string counter, CancellationToken cancellationToken = default);
    /// <summary>Atomically starts a per-ticket wait; false while one is still running.</summary>
    Task<bool> TryStartCooldownAsync(string ticket, TimeSpan cooldown, CancellationToken cancellationToken = default);
    Task RemoveAsync(string ticket, CancellationToken cancellationToken = default);
}
