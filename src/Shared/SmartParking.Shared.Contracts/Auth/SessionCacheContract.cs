namespace SmartParking.Shared.Contracts.Auth;

/// <summary>
/// Canonical Redis key contract for single-active user sessions and refresh tokens shared across Identity and all downstream microservices.
/// </summary>
public static class SessionCacheContract
{
    public const string UserSessionPrefix = "session:user:";
    public const string RefreshTokenPrefix = "refresh_token:";

    public static string ForUser(Guid userId) => $"{UserSessionPrefix}{userId}";

    public static string ForRefreshToken(string refreshToken) => $"{RefreshTokenPrefix}{refreshToken}";
}

