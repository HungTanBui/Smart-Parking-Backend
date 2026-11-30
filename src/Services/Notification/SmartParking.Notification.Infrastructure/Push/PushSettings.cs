using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.DTOs;

namespace SmartParking.Notification.Infrastructure.Push;

/// <summary>
/// Configuration for Web Push (VAPID) delivery, bound from the PushSettings section and environment variables.
/// </summary>
public class PushSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "PushSettings";

    /// <summary>Default VAPID subject URI when none is configured.</summary>
    public const string DefaultVapidSubject = "mailto:support@smartparking.vn";

    /// <summary>Whether Web Push delivery is enabled.</summary>
    public bool WebPushEnabled { get; set; } = true;

    /// <summary>VAPID subject claim ("mailto:..." or "https://...").</summary>
    public string VapidSubject { get; set; } = DefaultVapidSubject;

    /// <summary>Base64url-encoded uncompressed P-256 VAPID public key (65 bytes).</summary>
    public string VapidPublicKey { get; set; } = string.Empty;

    /// <summary>Base64url-encoded P-256 VAPID private key scalar (32 bytes).</summary>
    public string VapidPrivateKey { get; set; } = string.Empty;
}

/// <summary>
/// Resolves and caches the active VAPID keypair once at singleton initialization and exposes public push config.
/// </summary>
public class PushConfigurationProvider : IPushConfigProvider
{
    /// <summary>Whether Web Push delivery is enabled and ready with a valid VAPID keypair.</summary>
    public bool IsConfigured { get; }

    /// <summary>Resolved VAPID subject claim.</summary>
    public string Subject { get; }

    /// <summary>Base64url-encoded VAPID public key when configured, or null.</summary>
    public string? PublicKey { get; }

    /// <summary>Base64url-encoded VAPID private key when configured, or null. Never logged.</summary>
    public string? PrivateKey { get; }

    /// <summary>
    /// Initializes the provider, generating an ephemeral ECDSA P-256 keypair once if Web Push is enabled without keys.
    /// </summary>
    /// <param name="options">Bound push settings.</param>
    /// <param name="logger">Logger.</param>
    public PushConfigurationProvider(IOptions<PushSettings> options, ILogger<PushConfigurationProvider> logger)
    {
        var settings = options.Value;
        Subject = string.IsNullOrWhiteSpace(settings.VapidSubject)
            ? PushSettings.DefaultVapidSubject
            : settings.VapidSubject.Trim();

        if (!settings.WebPushEnabled)
        {
            IsConfigured = false;
            return;
        }

        if (!string.IsNullOrWhiteSpace(settings.VapidPublicKey) && !string.IsNullOrWhiteSpace(settings.VapidPrivateKey))
        {
            PublicKey = settings.VapidPublicKey.Trim();
            PrivateKey = settings.VapidPrivateKey.Trim();
            IsConfigured = true;
            return;
        }

        (PublicKey, PrivateKey) = GenerateEphemeralVapidKeys();
        IsConfigured = true;
        logger.LogInformation("Web Push enabled without configured VAPID keys; generated ephemeral P-256 keypair");
    }

    /// <inheritdoc />
    public PushConfigDto GetConfig() => new(IsConfigured, PublicKey);

    private static (string PublicKey, string PrivateKey) GenerateEphemeralVapidKeys()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = ecdsa.ExportParameters(includePrivateParameters: true);
        var pub = new byte[65];
        pub[0] = 0x04;
        WebPushCrypto.CopyPadded32(parameters.Q.X!, pub.AsSpan(1, 32));
        WebPushCrypto.CopyPadded32(parameters.Q.Y!, pub.AsSpan(33, 32));

        var priv = new byte[32];
        WebPushCrypto.CopyPadded32(parameters.D!, priv);

        return (WebPushCrypto.Base64UrlEncode(pub), WebPushCrypto.Base64UrlEncode(priv));
    }
}
