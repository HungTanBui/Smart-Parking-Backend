using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Identity.Application.Interfaces.Auth;

namespace SmartParking.Identity.Infrastructure.Authentication;

/// <summary>
/// Fake VNeID OpenID Connect provider for development and demos: the real VNeID needs a written agreement
/// with the Ministry of Public Security (Decree 69/2024). It follows the real flow seen on sso.dancuquocgia.gov.vn:
/// citizen ID + password, then a 6-digit code pushed to the VNeID app (or SMS), or a QR scan.
/// State lives in memory, so it only works with a single Identity instance.
/// </summary>
public class VneidMockProvider : IVneidMockProvider
{
    // Like the real VNeID, no citizen carries an email: SPACEIN asks for one and verifies it
    public record Citizen(string IdNumber, string Password, string FullName, string Gender, string PhoneNumber, string Birthdate)
    {
        // Stable pseudonymous subject; the citizen ID number itself never leaves the provider
        public string Subject =>
            "vneid-mock-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(IdNumber)))[..24].ToLowerInvariant();
    }

    public record OtpSent(string Otp, string Channel, int ResendAfterSeconds);

    private sealed class Session
    {
        public required string ClientId { get; init; }
        public required string RedirectUri { get; init; }
        public required string? State { get; init; }
        public required string Nonce { get; init; }
        public required string CodeChallenge { get; init; }
        public required DateTimeOffset ExpiresAt { get; init; }
        public Citizen? Citizen { get; set; }
        public string? Otp { get; set; }
        public DateTimeOffset OtpExpiresAt { get; set; }
        public DateTimeOffset ResendAllowedAt { get; set; }
        public int FailedAttempts { get; set; }
    }

    private sealed record IssuedCode(Citizen Citizen, string ClientId, string RedirectUri, string Nonce, string CodeChallenge, DateTimeOffset ExpiresAt);

    public static readonly IReadOnlyList<Citizen> Citizens =
    [
        new("001099012345", "Vneid@123", "Nguyễn Văn An", "Nam", "0912345678", "1999-05-12"),
        new("079300054321", "Vneid@123", "Trần Thị Bình", "Nữ", "0987654321", "2000-08-21"),
        new("048201067890", "Vneid@123", "Lê Hoàng Cường", "Nam", "0901122334", "2001-02-03"),
        new("092198076543", "Vneid@123", "Phạm Thị Dung", "Nữ", "0933445566", "1998-11-30"),
        new("031085123456", "Vneid@123", "Hoàng Minh Đức", "Nam", "0977112233", "1985-04-17"),
        new("052192234567", "Vneid@123", "Võ Thị Hồng", "Nữ", "0905667788", "1992-09-09"),
        new("075203345678", "Vneid@123", "Đặng Quốc Huy", "Nam", "0868223344", "2003-12-25"),
        new("001176456789", "Vneid@123", "Bùi Ngọc Lan", "Nữ", "0916334455", "1976-06-01"),
        new("038062567890", "Vneid@123", "Ngô Thanh Phong", "Nam", "0983556677", "1962-03-15"),
        new("079305678901", "Vneid@123", "Đỗ Thị Thu Trang", "Nữ", "0378990011", "2005-10-10")
    ];

    /// <summary>Registered vehicles per citizen ID number (fixed seed, see VneidMockVehicles).</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<VneidVehicle>> VehiclesByIdNumber =
        VneidMockVehicles.Generate(Citizens.Select(c => c.IdNumber).ToList());

    public static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(2);
    public const int MaxOtpAttempts = 5;

    private readonly VneidSettings _settings;
    private readonly TimeProvider _time;
    private readonly RsaSecurityKey _signingKey;
    private readonly ConcurrentDictionary<string, Session> _sessions = new();
    private readonly ConcurrentDictionary<string, IssuedCode> _codes = new();

    /// <summary>
    /// Creates the fake provider with a new RSA signing key for this process.
    /// </summary>
    /// <param name="settings">VNeID settings (authority, client and redirect URIs).</param>
    /// <param name="time">Clock used for session, code and token expiry.</param>
    public VneidMockProvider(IOptions<VneidSettings> settings, TimeProvider time)
    {
        _settings = settings.Value;
        _time = time;
        // A new key per process: tokens only need to live for one login
        _signingKey = new RsaSecurityKey(RSA.Create(2048)) { KeyId = "spacein-vneid-mock" };
    }

    public string Issuer => _settings.Authority.TrimEnd('/');

    public bool IsMockEnabled => _settings.IsMock && _settings.IsEnabled;

    public IReadOnlyList<VneidMockCitizen> GetDemoCitizens() =>
        Citizens.Select(c => new VneidMockCitizen(c.IdNumber, c.Password, c.FullName, c.Gender, c.Birthdate[..4])).ToList();

    /// <summary>
    /// Builds the OpenID Connect discovery document.
    /// </summary>
    /// <returns>Issuer, endpoints and supported algorithms.</returns>
    public object Discovery() => new Dictionary<string, object>
    {
        ["issuer"] = Issuer,
        ["authorization_endpoint"] = $"{Issuer}/authorize",
        ["token_endpoint"] = $"{Issuer}/token",
        ["jwks_uri"] = $"{Issuer}/jwks",
        ["response_types_supported"] = new[] { "code" },
        ["subject_types_supported"] = new[] { "pairwise" },
        ["id_token_signing_alg_values_supported"] = new[] { SecurityAlgorithms.RsaSha256 },
        ["code_challenge_methods_supported"] = new[] { "S256" },
        ["scopes_supported"] = new[] { "openid", "profile", "phone", "email" }
    };

    /// <summary>
    /// Builds the JSON Web Key Set with the public signing key.
    /// </summary>
    /// <returns>The JWKS JSON.</returns>
    public string JwksJson()
    {
        var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(_signingKey);
        jwk.Use = "sig";
        jwk.Alg = SecurityAlgorithms.RsaSha256;
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            keys = new[] { new { kty = jwk.Kty, use = jwk.Use, alg = jwk.Alg, kid = jwk.Kid, n = jwk.N, e = jwk.E } }
        });
    }

    /// <summary>
    /// Validates an authorization request and opens a login session.
    /// </summary>
    /// <param name="clientId">Client ID; must match the settings.</param>
    /// <param name="redirectUri">Callback URL; must be registered.</param>
    /// <param name="state">Opaque value echoed back to the callback.</param>
    /// <param name="nonce">Value copied into the ID token.</param>
    /// <param name="codeChallenge">PKCE S256 challenge.</param>
    /// <param name="codeChallengeMethod">PKCE method; must be "S256".</param>
    /// <param name="responseType">OAuth response_type; must be "code".</param>
    /// <returns>The new session ID.</returns>
    public string StartSession(string? clientId, string? redirectUri, string? state, string? nonce,
        string? codeChallenge, string? codeChallengeMethod, string? responseType)
    {
        if (responseType != "code") throw new VneidMockException("response_type phải là 'code'.");
        if (clientId != _settings.ClientId) throw new VneidMockException("client_id không hợp lệ.");
        if (redirectUri == null || !_settings.RedirectUris.Contains(redirectUri, StringComparer.Ordinal))
            throw new VneidMockException("redirect_uri chưa được đăng ký.");
        if (string.IsNullOrWhiteSpace(nonce)) throw new VneidMockException("Thiếu nonce.");
        if (codeChallengeMethod != "S256" || string.IsNullOrWhiteSpace(codeChallenge))
            throw new VneidMockException("Yêu cầu PKCE S256.");

        var sessionId = NewToken();
        _sessions[sessionId] = new Session
        {
            ClientId = clientId,
            RedirectUri = redirectUri,
            State = state,
            Nonce = nonce,
            CodeChallenge = codeChallenge,
            ExpiresAt = Now + SessionLifetime
        };
        return sessionId;
    }

    /// <summary>
    /// Ends the session and builds the callback URL that reports the cancel.
    /// </summary>
    /// <param name="sessionId">Login session ID.</param>
    /// <returns>The callback URL with error=access_denied and the state.</returns>
    public string CancelUrl(string sessionId)
    {
        var session = TakeSession(sessionId);
        return AppendQuery(session.RedirectUri, ("error", "access_denied"), ("state", session.State));
    }

    VneidMockOtpSent IVneidMockProvider.SubmitPassword(string sessionId, string? idNumber, string? password)
    {
        var sent = SubmitPassword(sessionId, idNumber, password);
        return new VneidMockOtpSent(sent.Otp, sent.Channel, sent.ResendAfterSeconds);
    }

    VneidMockOtpSent IVneidMockProvider.ResendOtp(string sessionId, bool viaSms)
    {
        var sent = ResendOtp(sessionId, viaSms);
        return new VneidMockOtpSent(sent.Otp, sent.Channel, sent.ResendAfterSeconds);
    }

    /// <summary>
    /// Checks a test citizen's ID number and password, then sends a code to the simulated app.
    /// </summary>
    /// <param name="sessionId">Login session ID.</param>
    /// <param name="idNumber">Citizen ID number typed by the user.</param>
    /// <param name="password">Password typed by the user.</param>
    /// <returns>The code sent, its channel and the resend wait.</returns>
    public OtpSent SubmitPassword(string sessionId, string? idNumber, string? password)
    {
        var session = GetSession(sessionId);
        var citizen = Citizens.FirstOrDefault(c => c.IdNumber == idNumber?.Trim() && c.Password == password)
            ?? throw new VneidMockException("Số định danh cá nhân hoặc mật khẩu không đúng.");

        session.Citizen = citizen;
        session.FailedAttempts = 0;
        return SendOtp(session, "app");
    }

    /// <summary>
    /// Sends a new code; the app channel is throttled, SMS is not (like the real page).
    /// </summary>
    /// <param name="sessionId">Login session ID.</param>
    /// <param name="viaSms">True to send by SMS, false to send to the app.</param>
    /// <returns>The code sent, its channel and the resend wait.</returns>
    public OtpSent ResendOtp(string sessionId, bool viaSms)
    {
        var session = GetSession(sessionId);
        if (session.Citizen == null) throw new VneidMockException("Vui lòng đăng nhập trước.");

        // The real page allows SMS at any time but throttles "Gửi lại mã" for 3 minutes
        if (!viaSms && Now < session.ResendAllowedAt)
        {
            var wait = (int)Math.Ceiling((session.ResendAllowedAt - Now).TotalSeconds);
            throw new VneidMockException($"Vui lòng chờ {wait} giây để gửi lại mã.");
        }

        return SendOtp(session, viaSms ? "sms" : "app");
    }

    /// <summary>
    /// Checks the code; ends the session after too many wrong codes.
    /// </summary>
    /// <param name="sessionId">Login session ID.</param>
    /// <param name="otp">Code typed by the user.</param>
    /// <returns>The callback URL carrying the authorization code.</returns>
    public string VerifyOtp(string sessionId, string? otp)
    {
        var session = GetSession(sessionId);
        if (session.Citizen == null || session.Otp == null) throw new VneidMockException("Vui lòng đăng nhập trước.");

        if (Now > session.OtpExpiresAt)
        {
            session.Otp = null;
            throw new VneidMockException("Mã xác nhận đã hết hạn. Vui lòng gửi lại mã.");
        }

        if (otp?.Trim() != session.Otp)
        {
            session.FailedAttempts++;
            if (session.FailedAttempts >= MaxOtpAttempts)
            {
                _sessions.TryRemove(sessionId, out _);
                throw new VneidMockException("Nhập sai mã quá 5 lần. Vui lòng đăng nhập lại từ đầu.");
            }
            throw new VneidMockException($"Mã xác nhận không đúng (còn {MaxOtpAttempts - session.FailedAttempts} lần).");
        }

        return IssueCode(sessionId, session.Citizen);
    }

    /// <summary>
    /// Simulates a QR scan by a test citizen and issues an authorization code.
    /// </summary>
    /// <param name="sessionId">Login session ID.</param>
    /// <param name="citizenIndex">Index of the test citizen in Citizens.</param>
    /// <returns>The callback URL carrying the authorization code.</returns>
    public string ScanQr(string sessionId, int citizenIndex)
    {
        GetSession(sessionId);
        if (citizenIndex < 0 || citizenIndex >= Citizens.Count) throw new VneidMockException("Công dân thử không tồn tại.");
        return IssueCode(sessionId, Citizens[citizenIndex]);
    }

    /// <summary>
    /// Token endpoint. Returns the signed ID token, or null for any invalid grant (OAuth "invalid_grant").
    /// </summary>
    /// <param name="grantType">Must be "authorization_code".</param>
    /// <param name="code">Single-use authorization code.</param>
    /// <param name="redirectUri">Must match the authorization request.</param>
    /// <param name="clientId">Client ID; must match the settings.</param>
    /// <param name="clientSecret">Client secret; must match the settings.</param>
    /// <param name="codeVerifier">PKCE verifier; its S256 hash must match the challenge.</param>
    /// <returns>The signed ID token, or null when the grant is invalid.</returns>
    public string? ExchangeCode(string? grantType, string? code, string? redirectUri, string? clientId,
        string? clientSecret, string? codeVerifier)
    {
        if (grantType != "authorization_code" || code == null || codeVerifier == null) return null;
        if (clientId != _settings.ClientId || clientSecret != _settings.ClientSecret) return null;

        // Remove first: an authorization code is single-use even when the exchange fails
        if (!_codes.TryRemove(code, out var issued)) return null;
        if (Now > issued.ExpiresAt || issued.ClientId != clientId || issued.RedirectUri != redirectUri) return null;

        var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(challenge), Encoding.ASCII.GetBytes(issued.CodeChallenge)))
            return null;

        var claims = new Dictionary<string, object>
        {
            ["sub"] = issued.Citizen.Subject,
            ["name"] = issued.Citizen.FullName,
            ["phone_number"] = issued.Citizen.PhoneNumber,
            ["birthdate"] = issued.Citizen.Birthdate,
            ["gender"] = issued.Citizen.Gender,
            ["identity_level"] = 2,
            // JSON array claim; the real VNeID shares vehicle data only with partners that are granted it
            ["vehicles"] = System.Text.Json.JsonSerializer.SerializeToElement(
                VehiclesByIdNumber[issued.Citizen.IdNumber], System.Text.Json.JsonSerializerOptions.Web),
            ["nonce"] = issued.Nonce
        };

        var now = Now.UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = clientId,
            Claims = claims,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(5),
            SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.RsaSha256)
        });
    }

    /// <summary>
    /// Generates a new 6-digit code for the session and starts its expiry and resend wait.
    /// </summary>
    /// <param name="session">Login session.</param>
    /// <param name="channel">"app" or "sms".</param>
    /// <returns>The code sent, its channel and the resend wait.</returns>
    private OtpSent SendOtp(Session session, string channel)
    {
        session.Otp = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        session.OtpExpiresAt = Now + OtpLifetime;
        session.ResendAllowedAt = Now + ResendCooldown;
        return new OtpSent(session.Otp, channel, (int)ResendCooldown.TotalSeconds);
    }

    /// <summary>
    /// Ends the session and issues a short-lived authorization code for the citizen.
    /// </summary>
    /// <param name="sessionId">Login session ID.</param>
    /// <param name="citizen">Citizen who signed in.</param>
    /// <returns>The callback URL carrying the code and the state.</returns>
    private string IssueCode(string sessionId, Citizen citizen)
    {
        var session = TakeSession(sessionId);
        var code = NewToken();
        _codes[code] = new IssuedCode(citizen, session.ClientId, session.RedirectUri, session.Nonce, session.CodeChallenge, Now + CodeLifetime);
        return AppendQuery(session.RedirectUri, ("code", code), ("state", session.State));
    }

    /// <summary>
    /// Gets a live session, dropping it when expired.
    /// </summary>
    /// <param name="sessionId">Login session ID.</param>
    /// <returns>The session.</returns>
    private Session GetSession(string sessionId)
    {
        if (_sessions.TryGetValue(sessionId, out var session) && Now <= session.ExpiresAt) return session;
        _sessions.TryRemove(sessionId, out _);
        throw new VneidMockException("Phiên đăng nhập đã hết hạn. Vui lòng quay lại SPACEIN và thử lại.");
    }

    /// <summary>
    /// Gets a live session and removes it so it cannot be used again.
    /// </summary>
    /// <param name="sessionId">Login session ID.</param>
    /// <returns>The session.</returns>
    private Session TakeSession(string sessionId)
    {
        var session = GetSession(sessionId);
        _sessions.TryRemove(sessionId, out _);
        return session;
    }

    private DateTimeOffset Now => _time.GetUtcNow();

    /// <summary>
    /// Creates a random URL-safe token (256 bits).
    /// </summary>
    /// <returns>The token.</returns>
    private static string NewToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// Appends query parameters to a URL, skipping null values.
    /// </summary>
    /// <param name="url">Base URL, with or without a query.</param>
    /// <param name="items">Parameters to add.</param>
    /// <returns>The URL with the parameters.</returns>
    private static string AppendQuery(string url, params (string Key, string? Value)[] items)
    {
        var query = string.Join("&", items.Where(i => i.Value != null)
            .Select(i => $"{i.Key}={Uri.EscapeDataString(i.Value!)}"));
        return url + (url.Contains('?') ? "&" : "?") + query;
    }
}
