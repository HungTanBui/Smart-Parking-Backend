using System.Collections.Concurrent;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;

namespace SmartParking.Identity.Tests.Infrastructure;

/// <summary>
/// Stands in for Google: each test registers an id token -> payload mapping.
/// Unknown tokens behave like a bad/expired Google token.
/// </summary>
public class FakeGoogleTokenValidator : IGoogleTokenValidator
{
    private readonly ConcurrentDictionary<string, GoogleUserInfo> _tokens = new();

    public string Register(GoogleUserInfo info)
    {
        var token = $"fake-google-token-{Guid.NewGuid():N}";
        _tokens[token] = info;
        return token;
    }

    public Task<GoogleUserInfo> ValidateAsync(string idToken, CancellationToken cancellationToken = default)
    {
        if (_tokens.TryGetValue(idToken, out var info))
        {
            return Task.FromResult(info);
        }

        throw new UnauthorizedException(ErrorCodes.GoogleTokenInvalid, AuthMessages.GoogleTokenInvalid);
    }
}
