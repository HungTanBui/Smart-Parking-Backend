namespace SmartParking.Payment.Infrastructure.Configuration;

/// <summary>
/// Configuration options for connecting to the VNPAY payment gateway.
/// </summary>
public class VnpaySettings
{
    /// <summary>
    /// Configuration section key name in appsettings.json.
    /// </summary>
    public const string SectionName = "Vnpay";

    /// <summary>
    /// Terminal / Merchant website identifier provided by VNPAY.
    /// </summary>
    public string TmnCode { get; set; } = string.Empty;

    /// <summary>
    /// Cryptographic secret key used for calculating HMAC-SHA512 signatures.
    /// </summary>
    public string HashSecret { get; set; } = string.Empty;

    /// <summary>
    /// Gateway payment base endpoint URL (Sandbox or Production).
    /// </summary>
    public string BaseUrl { get; set; } = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";

    /// <summary>
    /// Default customer browser redirection URL upon payment completion.
    /// </summary>
    public string ReturnUrl { get; set; } = "http://localhost:5173/payment/vnpay-return";

    /// <summary>
    /// VNPAY API version (typically "2.1.0").
    /// </summary>
    public string Version { get; set; } = "2.1.0";

    /// <summary>
    /// VNPAY payment command (typically "pay").
    /// </summary>
    public string Command { get; set; } = "pay";

    /// <summary>
    /// Currency code (e.g. "VND").
    /// </summary>
    public string CurrCode { get; set; } = "VND";

    /// <summary>
    /// Display locale code (e.g. "vn" or "en").
    /// </summary>
    public string Locale { get; set; } = "vn";
}

