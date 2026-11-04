namespace SmartParking.Payment.Infrastructure.Configuration;

/// <summary>
/// Configuration options for connecting to the PayOS payment gateway.
/// </summary>
public class PayosSettings
{
    /// <summary>
    /// Configuration section key name in appsettings.json.
    /// </summary>
    public const string SectionName = "Payos";

    /// <summary>
    /// Client ID provided by PayOS dashboard.
    /// </summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>
    /// API Key provided by PayOS dashboard.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Checksum key used to verify HMAC-SHA256 signatures of webhook payloads.
    /// </summary>
    public string ChecksumKey { get; set; } = string.Empty;

    /// <summary>
    /// Default customer browser redirection URL upon payment success.
    /// </summary>
    public string ReturnUrl { get; set; } = "http://localhost:5173/payment/payos-return";

    /// <summary>
    /// Default customer browser redirection URL upon payment cancellation.
    /// </summary>
    public string CancelUrl { get; set; } = "http://localhost:5173/payment/payos-return?cancel=true";
}

