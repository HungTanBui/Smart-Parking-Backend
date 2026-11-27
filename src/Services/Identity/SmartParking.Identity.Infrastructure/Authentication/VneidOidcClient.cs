using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;

namespace SmartParking.Identity.Infrastructure.Authentication;

/// <summary>
/// Standard OpenID Connect authorization-code client. Works the same against the built-in mock and a real VNeID provider.
/// </summary>
public class VneidOidcClient : IVneidClient
{
    private readonly HttpClient _httpClient;
    private readonly VneidSettings _settings;
    private readonly ILogger<VneidOidcClient> _logger;

    /// <summary>
    /// Creates the OpenID Connect client.
    /// </summary>
    /// <param name="httpClient">HTTP client for discovery, JWKS and token calls.</param>
    /// <param name="settings">VNeID authority and client settings.</param>
    /// <param name="logger">Logger for rejected logins.</param>
    public VneidOidcClient(HttpClient httpClient, IOptions<VneidSettings> settings, ILogger<VneidOidcClient> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
    }

    /// <summary>
    /// Exchanges an authorization code (with PKCE) for a verified ID token and checks its nonce.
    /// </summary>
    /// <param name="code">Authorization code from the VNeID callback.</param>
    /// <param name="codeVerifier">PKCE verifier matching the challenge.</param>
    /// <param name="redirectUri">Redirect URI used in the authorization request.</param>
    /// <param name="nonce">Nonce sent in the authorization request.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The verified VNeID identity.</returns>
    public async Task<VneidUserInfo> ExchangeCodeAsync(
        string code, string codeVerifier, string redirectUri, string nonce, CancellationToken cancellationToken = default)
    {
        if (!_settings.IsEnabled)
        {
            _logger.LogWarning("VNeID login requested but VneidSettings is not configured.");
            throw new ServiceUnavailableException(ErrorCodes.VneidNotConfigured, ErrorCodes.MSG_VNEID_LOGIN_NOT_CONFIGURED);
        }

        IDictionary<string, object> claims;
        try
        {
            claims = await ExchangeAndValidateAsync(code, codeVerifier, redirectUri, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException
                                       or ArgumentException or SecurityTokenException)
        {
            _logger.LogInformation("Rejected VNeID login: {Reason}", ex.Message);
            throw new UnauthorizedException(ErrorCodes.VneidTokenInvalid, ErrorCodes.MSG_VNEID_TOKEN_INVALID);
        }

        // nonce ties the ID token to the browser session that started the login (replay protection)
        if (Claim(claims, "nonce") != nonce)
        {
            _logger.LogInformation("Rejected VNeID ID token: nonce mismatch.");
            throw new UnauthorizedException(ErrorCodes.VneidTokenInvalid, ErrorCodes.MSG_VNEID_TOKEN_INVALID);
        }

        var subject = Claim(claims, "sub");
        var name = Claim(claims, "name");
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(name))
        {
            throw new UnauthorizedException(ErrorCodes.VneidTokenInvalid, ErrorCodes.MSG_VNEID_TOKEN_INVALID);
        }

        return new VneidUserInfo(
            Subject: subject,
            FullName: name,
            PhoneNumber: Claim(claims, "phone_number"),
            Email: Claim(claims, "email"),
            Birthdate: Claim(claims, "birthdate"),
            Vehicles: Vehicles(claims));
    }

    /// <summary>
    /// Reads the optional "vehicles" JSON array claim.
    /// </summary>
    /// <param name="claims">Claims of the ID token.</param>
    /// <returns>The vehicles, or an empty list when the claim is missing or malformed.</returns>
    private IReadOnlyList<VneidVehicle> Vehicles(IDictionary<string, object> claims)
    {
        if (!claims.TryGetValue("vehicles", out var value) || value == null) return [];
        try
        {
            // The token library hands back an array claim as a list, but a one-item array as the item itself
            var json = JsonSerializer.SerializeToElement(value);
            return json.ValueKind == JsonValueKind.Object
                ? [json.Deserialize<VneidVehicle>(JsonSerializerOptions.Web)!]
                : json.Deserialize<List<VneidVehicle>>(JsonSerializerOptions.Web) ?? [];
        }
        catch (JsonException ex)
        {
            // Vehicles are optional extras: a bad claim must not block the login
            _logger.LogInformation("Ignored malformed VNeID vehicles claim: {Reason}", ex.Message);
            return [];
        }
    }

    /// <summary>
    /// Reads the discovery document and JWKS, calls the token endpoint and validates the ID token signature, issuer and audience.
    /// </summary>
    /// <param name="code">Authorization code.</param>
    /// <param name="codeVerifier">PKCE verifier.</param>
    /// <param name="redirectUri">Redirect URI used in the authorization request.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The claims of the validated ID token.</returns>
    private async Task<IDictionary<string, object>> ExchangeAndValidateAsync(
        string code, string codeVerifier, string redirectUri, CancellationToken cancellationToken)
    {
        // shortcut: discovery and JWKS are fetched on every login, cache them if login traffic grows
        var authority = _settings.Authority.TrimEnd('/');
        using var discovery = JsonDocument.Parse(
            await _httpClient.GetStringAsync($"{authority}/.well-known/openid-configuration", cancellationToken));
        var root = discovery.RootElement;
        var issuer = root.GetProperty("issuer").GetString();
        var tokenEndpoint = root.GetProperty("token_endpoint").GetString()!;
        var jwks = new JsonWebKeySet(
            await _httpClient.GetStringAsync(root.GetProperty("jwks_uri").GetString(), cancellationToken));

        using var response = await _httpClient.PostAsync(tokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = _settings.ClientId,
            ["client_secret"] = _settings.ClientSecret,
            ["code_verifier"] = codeVerifier
        }), cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new SecurityTokenException($"Token endpoint returned {(int)response.StatusCode}: {body}");
        }

        using var tokenJson = JsonDocument.Parse(body);
        var idToken = tokenJson.RootElement.GetProperty("id_token").GetString();

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuer = issuer,
            ValidAudience = _settings.ClientId,
            IssuerSigningKeys = jwks.GetSigningKeys(),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ClockSkew = TimeSpan.FromMinutes(2)
        });

        if (!result.IsValid)
        {
            throw result.Exception as SecurityTokenException ?? new SecurityTokenException("ID token is invalid.");
        }

        return result.Claims;
    }

    /// <summary>
    /// Reads a non-empty claim value.
    /// </summary>
    /// <param name="claims">Claims of the ID token.</param>
    /// <param name="name">Claim name.</param>
    /// <returns>The claim value, or null when it is missing or empty.</returns>
    private static string? Claim(IDictionary<string, object> claims, string name) =>
        claims.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value?.ToString()) ? value.ToString() : null;
}
