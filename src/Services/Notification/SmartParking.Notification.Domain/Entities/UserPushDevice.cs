using System.Security.Cryptography;
using System.Text;
using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Domain.Entities;

/// <summary>
/// A registered external push subscription or device token belonging to a user.
/// </summary>
public class UserPushDevice
{
    /// <summary>Unique identifier of the registered push device.</summary>
    public Guid Id { get; private set; }

    /// <summary>Owner user identifier.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Push delivery platform.</summary>
    public PushPlatform Platform { get; private set; }

    /// <summary>Web Push endpoint URL or FCM device token.</summary>
    public string EndpointOrToken { get; private set; } = string.Empty;

    /// <summary>Lowercase SHA-256 hex digest of <see cref="EndpointOrToken"/> for uniqueness and lookup.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>Base64url-encoded P-256 ECDH public key for Web Push subscriptions.</summary>
    public string? P256dh { get; private set; }

    /// <summary>Base64url-encoded authentication secret for Web Push subscriptions.</summary>
    public string? Auth { get; private set; }

    /// <summary>Optional human-friendly device label.</summary>
    public string? DeviceName { get; private set; }

    /// <summary>Whether this device subscription is active.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAtUtc { get; private set; }

    /// <summary>Timestamp (UTC) when the device was last registered, refreshed, or deactivated.</summary>
    public DateTime LastSeenAtUtc { get; private set; }

    private UserPushDevice() { }

    /// <summary>
    /// Computes the lowercase SHA-256 hex digest of a push endpoint URL or device token.
    /// </summary>
    /// <param name="endpointOrToken">Push endpoint URL or token.</param>
    /// <returns>64-character lowercase hexadecimal SHA-256 digest.</returns>
    public static string ComputeHash(string endpointOrToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointOrToken);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(endpointOrToken.Trim()));
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>
    /// Creates an active push device registration.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="platform">Push delivery platform.</param>
    /// <param name="endpointOrToken">Web Push endpoint URL or FCM token.</param>
    /// <param name="p256dh">Base64url-encoded P-256 client public key (WebPush).</param>
    /// <param name="auth">Base64url-encoded auth secret (WebPush).</param>
    /// <param name="deviceName">Optional device name.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <returns>The created push device entity.</returns>
    public static UserPushDevice Create(
        Guid userId,
        PushPlatform platform,
        string endpointOrToken,
        string? p256dh,
        string? auth,
        string? deviceName,
        DateTime nowUtc)
    {
        var normalized = endpointOrToken.Trim();
        return new UserPushDevice
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Platform = platform,
            EndpointOrToken = normalized,
            TokenHash = ComputeHash(normalized),
            P256dh = p256dh,
            Auth = auth,
            DeviceName = deviceName,
            IsActive = true,
            CreatedAtUtc = nowUtc,
            LastSeenAtUtc = nowUtc
        };
    }

    /// <summary>
    /// Refreshes subscription keys, device metadata, and marks the device active.
    /// </summary>
    /// <param name="endpointOrToken">Web Push endpoint URL or FCM token.</param>
    /// <param name="p256dh">Updated P-256 public key (WebPush).</param>
    /// <param name="auth">Updated auth secret (WebPush).</param>
    /// <param name="deviceName">Updated optional device name.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void Refresh(string endpointOrToken, string? p256dh, string? auth, string? deviceName, DateTime nowUtc)
    {
        var normalized = endpointOrToken.Trim();
        EndpointOrToken = normalized;
        TokenHash = ComputeHash(normalized);
        P256dh = p256dh;
        Auth = auth;
        DeviceName = deviceName;
        IsActive = true;
        LastSeenAtUtc = nowUtc;
    }

    /// <summary>
    /// Marks the push device inactive so no further deliveries target it.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void Deactivate(DateTime nowUtc)
    {
        IsActive = false;
        LastSeenAtUtc = nowUtc;
    }
}
