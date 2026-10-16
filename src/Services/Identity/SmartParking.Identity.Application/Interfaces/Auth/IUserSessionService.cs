namespace SmartParking.Identity.Application.Interfaces.Auth;

public class UserSessionModel
{
    public Guid SessionId { get; set; }
    public string? IpAddress { get; set; }
    public string? DeviceInfo { get; set; }
    public DateTime LoggedInAt { get; set; }
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime RefreshTokenExpiryTime { get; set; }
}

public interface IUserSessionService
{
    Task<Guid> CreateSessionAsync(
        Guid userId,
        string? ipAddress,
        string? deviceInfo,
        string refreshToken,
        TimeSpan sessionExpiry,
        TimeSpan refreshTokenExpiry,
        CancellationToken cancellationToken = default);

    Task<bool> ValidateSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default);

    Task<UserSessionModel?> GetCurrentSessionAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<Guid?> GetUserIdByRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default);

    Task RevokeSessionAsync(Guid userId, CancellationToken cancellationToken = default);
}
