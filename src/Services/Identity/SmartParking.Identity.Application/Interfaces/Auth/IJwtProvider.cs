using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Application.Interfaces.Auth;

public interface IJwtProvider
{
    string Generate(User user, string roleName, Guid? sessionId = null);
    string GenerateRefreshToken();

    /// <summary>Access token lifetime from configuration (JwtSettings:ExpiryMinutes / JWT_EXPIRY_MINUTES).</summary>
    TimeSpan AccessTokenLifetime { get; }

    /// <summary>Refresh token lifetime from configuration (JwtSettings:RefreshTokenExpiryDays / JWT_REFRESH_TOKEN_EXPIRY_DAYS).</summary>
    TimeSpan RefreshTokenLifetime { get; }
}
