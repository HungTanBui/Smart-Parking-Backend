using SmartParking.Identity.Application.Features.Auth.Commands.Login;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Application.Common.Services;

public class AuthTokenIssuer : IAuthTokenIssuer
{
    private readonly IJwtProvider _jwtProvider;
    private readonly IUserSessionService _userSessionService;

    public AuthTokenIssuer(
        IJwtProvider jwtProvider,
        IUserSessionService userSessionService)
    {
        _jwtProvider = jwtProvider;
        _userSessionService = userSessionService;
    }

    public async Task<LoginResult> IssueAsync(
        User user,
        string? ipAddress,
        string? deviceInfo,
        CancellationToken cancellationToken = default)
    {
        var roleName = user.Role?.RoleName ?? Roles.User;
        var refreshToken = _jwtProvider.GenerateRefreshToken();

        // Create (or rotate) the single active session in Redis (session + refresh token in Redis, pure domain User in DB).
        // Lifetimes come from JwtSettings so the token's exp, expiresIn and the Redis TTL always agree.
        var sessionId = await _userSessionService.CreateSessionAsync(
            user.UserId,
            ipAddress,
            deviceInfo,
            refreshToken,
            _jwtProvider.AccessTokenLifetime,
            _jwtProvider.RefreshTokenLifetime,
            cancellationToken);

        var accessToken = _jwtProvider.Generate(user, roleName, sessionId);

        return new LoginResult(
            AccessToken: accessToken,
            RefreshToken: refreshToken,
            TokenType: "Bearer",
            ExpiresIn: (int)_jwtProvider.AccessTokenLifetime.TotalSeconds,
            User: new UserDto(
                UserId: user.UserId,
                Email: user.Email,
                FullName: user.FullName,
                Role: roleName,
                AvatarUrl: user.AvatarUrl
            )
        );
    }
}
