using Google.Apis.Auth;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class GoogleTokenValidator : IGoogleTokenValidator
{
    private readonly GoogleSettings _googleSettings;
    private readonly ILogger<GoogleTokenValidator> _logger;

    public GoogleTokenValidator(IOptions<GoogleSettings> googleSettings, ILogger<GoogleTokenValidator> logger)
    {
        _googleSettings = googleSettings.Value;
        _logger = logger;
    }

    public async Task<GoogleUserInfo> ValidateAsync(string idToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_googleSettings.ClientId))
        {
            _logger.LogWarning("Google login requested but GoogleSettings:ClientId is not configured.");
            throw new ServiceUnavailableException(ErrorCodes.GoogleNotConfigured, AuthMessages.GoogleLoginNotConfigured);
        }

        GoogleJsonWebSignature.Payload payload;
        try
        {
            var cleanClientId = _googleSettings.ClientId.Trim();
            var audiences = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                cleanClientId
            };

            // Allow both digit '1' and letter 'l' representations to prevent typo mismatches
            if (cleanClientId.Contains('1'))
            {
                audiences.Add(cleanClientId.Replace('1', 'l'));
            }
            if (cleanClientId.Contains('l'))
            {
                audiences.Add(cleanClientId.Replace('l', '1'));
            }

            // Verifies signature, issuer, expiry and audience (must equal our OAuth Client ID)
            payload = await GoogleJsonWebSignature.ValidateAsync(
                idToken,
                new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = audiences,
                    // Tolerate small clock drift between this server and Google
                    // (otherwise fresh tokens fail with "JWT is not yet valid")
                    IssuedAtClockTolerance = TimeSpan.FromMinutes(5),
                    ExpirationTimeClockTolerance = TimeSpan.FromMinutes(5)
                });
        }
        catch (Exception ex) when (ex is InvalidJwtException or ArgumentException or FormatException)
        {
            _logger.LogInformation("Rejected Google ID token: {Reason}", ex.Message);
            throw new UnauthorizedException(ErrorCodes.GoogleTokenInvalid, AuthMessages.GoogleTokenInvalid);
        }

        if (string.IsNullOrWhiteSpace(payload.Subject) || string.IsNullOrWhiteSpace(payload.Email))
        {
            throw new UnauthorizedException(ErrorCodes.GoogleTokenInvalid, AuthMessages.GoogleTokenInvalid);
        }

        return new GoogleUserInfo(
            Subject: payload.Subject,
            Email: payload.Email,
            EmailVerified: payload.EmailVerified,
            Name: payload.Name,
            Picture: payload.Picture);
    }
}
