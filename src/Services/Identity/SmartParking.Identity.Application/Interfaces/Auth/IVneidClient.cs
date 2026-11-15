namespace SmartParking.Identity.Application.Interfaces.Auth;

/// <summary>
/// Library-neutral view of a verified VNeID ID token. The citizen ID number is never part of it.
/// </summary>
public record VneidUserInfo(
    string Subject,
    string FullName,
    string? PhoneNumber,
    string? Email,
    string? Birthdate,
    IReadOnlyList<VneidVehicle>? Vehicles = null
);

/// <summary>
/// A vehicle registered to the citizen, as carried in the VNeID "vehicles" claim.
/// VehicleType matches the Vehicle service enum names ("Car", "Motorbike"); EngineType its EngineTypes values.
/// </summary>
public record VneidVehicle(
    string LicensePlate,
    string VehicleType,
    string EngineType,
    string Brand,
    string Model,
    string Color
);

public interface IVneidClient
{
    /// <summary>
    /// Exchanges an OpenID Connect authorization code (with PKCE) for a verified ID token.
    /// Throws InvalidOperationException with a user-facing message when the exchange or the token is invalid.
    /// </summary>
    /// <param name="code">Authorization code from the VNeID callback.</param>
    /// <param name="codeVerifier">PKCE verifier matching the challenge sent to VNeID.</param>
    /// <param name="redirectUri">Redirect URI used in the authorization request.</param>
    /// <param name="nonce">Nonce sent in the authorization request; must match the ID token.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The verified VNeID identity.</returns>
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
    /// <summary>
    /// Stores a pending login for a few minutes and returns its random ticket.
    /// </summary>
    /// <param name="info">Verified VNeID identity waiting for an email.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The random ticket.</returns>
    Task<string> CreateAsync(VneidUserInfo info, CancellationToken cancellationToken = default);
    /// <summary>
    /// Reads a pending login.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The pending login, or null when the ticket is unknown or expired.</returns>
    Task<VneidPendingLogin?> GetAsync(string ticket, CancellationToken cancellationToken = default);
    /// <summary>
    /// Saves the pending login and restarts its lifetime.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="pending">Updated pending login data.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes when the login is saved.</returns>
    Task ExtendAsync(string ticket, VneidPendingLogin pending, CancellationToken cancellationToken = default);
    /// <summary>
    /// Atomically adds one to a per-ticket counter and returns the new value (parallel calls never share a value).
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="counter">Counter name, for example "attempts" or "sends".</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The counter value after the increment.</returns>
    Task<long> IncrementAsync(string ticket, string counter, CancellationToken cancellationToken = default);
    /// <summary>
    /// Atomically starts a per-ticket wait; false while one is still running.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="cooldown">Length of the wait.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True when the wait was started, false when one is still running.</returns>
    Task<bool> TryStartCooldownAsync(string ticket, TimeSpan cooldown, CancellationToken cancellationToken = default);
    /// <summary>
    /// Deletes a pending login with its counters and wait.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes when the login is removed.</returns>
    Task RemoveAsync(string ticket, CancellationToken cancellationToken = default);
}

public class VneidMockException(string message) : Exception(message);

public record VneidMockCitizen(string IdNumber, string Password, string FullName, string Gender, string BirthYear);

public record VneidMockOtpSent(string Otp, string Channel, int ResendAfterSeconds);

public interface IVneidMockProvider
{
    bool IsMockEnabled { get; }
    IReadOnlyList<VneidMockCitizen> GetDemoCitizens();
    object Discovery();
    string JwksJson();
    string StartSession(string? clientId, string? redirectUri, string? state, string? nonce,
        string? codeChallenge, string? codeChallengeMethod, string? responseType);
    string CancelUrl(string sessionId);
    VneidMockOtpSent SubmitPassword(string sessionId, string? idNumber, string? password);
    VneidMockOtpSent ResendOtp(string sessionId, bool viaSms);
    string VerifyOtp(string sessionId, string? otp);
    string ScanQr(string sessionId, int citizenIndex);
    string? ExchangeCode(string? grantType, string? code, string? redirectUri, string? clientId,
        string? clientSecret, string? codeVerifier);
}
