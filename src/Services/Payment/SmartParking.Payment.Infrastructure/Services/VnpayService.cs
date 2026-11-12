using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Infrastructure.Configuration;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Service implementation for VNPAY payment gateway communication and HMAC-SHA512 signature validation.
/// </summary>
public class VnpayService : IVnpayService
{
    private static readonly TimeZoneInfo VietnamTimeZone = GetVietnamTimeZone();
    private readonly VnpaySettings _settings;
    private readonly ILogger<VnpayService> _logger;

    private static TimeZoneInfo GetVietnamTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.CreateCustomTimeZone("VN", TimeSpan.FromHours(7), "Vietnam Time", "Vietnam Time");
            }
        }
    }

    /// <summary>
    /// Gets the payment method handled by this service (VNPAY).
    /// </summary>
    public SmartParking.Payment.Domain.Enums.PaymentMethod Method => SmartParking.Payment.Domain.Enums.PaymentMethod.Vnpay;

    /// <summary>
    /// Initializes a new instance of VnpayService.
    /// </summary>
    /// <param name="options">Injected VNPAY settings.</param>
    /// <param name="logger">Logger instance.</param>
    public VnpayService(IOptions<VnpaySettings> options, ILogger<VnpayService> logger)
    {
        _settings = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Builds the payment gateway redirect URL with cryptographic HMAC-SHA512 checksum.
    /// </summary>
    /// <param name="request">Payment initialization request parameters.</param>
    /// <returns>Full redirection URL to VNPAY Sandbox/Production gateway.</returns>
    public string CreatePaymentUrl(VnpayPaymentRequest request)
    {
        var rawAmount = Convert.ToInt64(request.Amount * 100);
        var vnCreatedDate = request.CreatedDate.Kind == DateTimeKind.Utc
            ? TimeZoneInfo.ConvertTimeFromUtc(request.CreatedDate, VietnamTimeZone)
            : TimeZoneInfo.ConvertTime(request.CreatedDate, VietnamTimeZone);
        var createDate = vnCreatedDate.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var expireDate = vnCreatedDate.AddMinutes(15).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var returnUrl = string.IsNullOrWhiteSpace(request.ReturnUrl) ? _settings.ReturnUrl : request.ReturnUrl;

        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Version"] = _settings.Version,
            ["vnp_Command"] = _settings.Command,
            ["vnp_TmnCode"] = _settings.TmnCode,
            ["vnp_Amount"] = rawAmount.ToString(CultureInfo.InvariantCulture),
            ["vnp_CreateDate"] = createDate,
            ["vnp_ExpireDate"] = expireDate,
            ["vnp_CurrCode"] = _settings.CurrCode,
            ["vnp_IpAddr"] = string.IsNullOrWhiteSpace(request.IpAddress) ? "127.0.0.1" : request.IpAddress,
            ["vnp_Locale"] = _settings.Locale,
            ["vnp_OrderInfo"] = request.OrderInfo,
            ["vnp_OrderType"] = "other",
            ["vnp_ReturnUrl"] = returnUrl,
            ["vnp_TxnRef"] = request.TransactionReference
        };

        var queryBuilder = new StringBuilder();
        var hashDataBuilder = new StringBuilder();

        foreach (var (key, value) in parameters)
        {
            if (string.IsNullOrWhiteSpace(value))
                continue;

            if (queryBuilder.Length > 0)
            {
                queryBuilder.Append('&');
                hashDataBuilder.Append('&');
            }

            var encodedKey = WebUtility.UrlEncode(key);
            var encodedValue = WebUtility.UrlEncode(value);

            queryBuilder.Append($"{encodedKey}={encodedValue}");
            hashDataBuilder.Append($"{encodedKey}={encodedValue}");
        }

        var secureHash = ComputeHmacSha512(_settings.HashSecret, hashDataBuilder.ToString());
        queryBuilder.Append($"&vnp_SecureHash={secureHash}");

        return $"{_settings.BaseUrl}?{queryBuilder}";
    }

    /// <summary>
    /// Validates the checksum and extracts transactional data from VNPAY query parameters.
    /// </summary>
    /// <param name="queryParameters">Key-value dictionary of parameters received from VNPAY callback/IPN.</param>
    /// <returns>The validation and parsing result.</returns>
    public VnpayCallbackResult ValidateCallback(IDictionary<string, string> queryParameters)
    {
        if (queryParameters == null || queryParameters.Count == 0)
        {
            return new VnpayCallbackResult(
                IsSuccess: false,
                IsValidSignature: false,
                TransactionReference: string.Empty,
                VnpayTransactionNo: null,
                Amount: 0,
                BankCode: null,
                BankTranNo: null,
                CardType: null,
                ResponseCode: null,
                TransactionStatus: null,
                PayDate: null,
                ErrorMessage: "Query parameters are empty.");
        }

        var incomingHash = string.Empty;
        var filteredParams = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var (key, value) in queryParameters)
        {
            if (string.Equals(key, "vnp_SecureHash", StringComparison.OrdinalIgnoreCase))
            {
                incomingHash = value;
                continue;
            }

            if (string.Equals(key, "vnp_SecureHashType", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (key.StartsWith("vnp_", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(value))
            {
                filteredParams[key] = value;
            }
        }

        var hashDataBuilder = new StringBuilder();
        foreach (var (key, value) in filteredParams)
        {
            if (hashDataBuilder.Length > 0)
            {
                hashDataBuilder.Append('&');
            }

            var encodedKey = WebUtility.UrlEncode(key);
            var encodedValue = WebUtility.UrlEncode(value);
            hashDataBuilder.Append($"{encodedKey}={encodedValue}");
        }

        var isValidSignature = VerifySignature(incomingHash, hashDataBuilder.ToString());

        filteredParams.TryGetValue("vnp_TxnRef", out var txnRef);
        filteredParams.TryGetValue("vnp_TransactionNo", out var vnpayTranNo);
        filteredParams.TryGetValue("vnp_BankCode", out var bankCode);
        filteredParams.TryGetValue("vnp_BankTranNo", out var bankTranNo);
        filteredParams.TryGetValue("vnp_CardType", out var cardType);
        filteredParams.TryGetValue("vnp_ResponseCode", out var responseCode);
        filteredParams.TryGetValue("vnp_TransactionStatus", out var transactionStatus);

        decimal parsedAmount = 0;
        if (filteredParams.TryGetValue("vnp_Amount", out var rawAmountStr) && long.TryParse(rawAmountStr, out var rawAmount))
        {
            parsedAmount = rawAmount / 100m;
        }

        DateTime? payDate = null;
        if (filteredParams.TryGetValue("vnp_PayDate", out var payDateStr) &&
            DateTime.TryParseExact(payDateStr, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
        {
            payDate = TimeZoneInfo.ConvertTimeToUtc(parsedDate, VietnamTimeZone);
        }

        var isSuccess = isValidSignature &&
                        string.Equals(responseCode, "00", StringComparison.OrdinalIgnoreCase) &&
                        (string.IsNullOrEmpty(transactionStatus) || string.Equals(transactionStatus, "00", StringComparison.OrdinalIgnoreCase));

        return new VnpayCallbackResult(
            IsSuccess: isSuccess,
            IsValidSignature: isValidSignature,
            TransactionReference: txnRef ?? string.Empty,
            VnpayTransactionNo: vnpayTranNo,
            Amount: parsedAmount,
            BankCode: bankCode,
            BankTranNo: bankTranNo,
            CardType: cardType,
            ResponseCode: responseCode,
            TransactionStatus: transactionStatus,
            PayDate: payDate,
            ErrorMessage: isSuccess ? null : GetVnpayErrorMessage(responseCode));
    }

    /// <summary>
    /// Verifies the incoming VNPAY checksum in constant time. Always fails when no hash secret is configured.
    /// </summary>
    /// <param name="incomingHash">The vnp_SecureHash value received.</param>
    /// <param name="hashData">The canonical query string that was signed.</param>
    /// <returns>True when the checksum matches.</returns>
    private bool VerifySignature(string? incomingHash, string hashData)
    {
        if (string.IsNullOrWhiteSpace(_settings.HashSecret))
        {
            // Fail closed: without a secret every unsigned callback would otherwise match an empty hash.
            _logger.LogError("Vnpay:HashSecret is not configured. Rejecting VNPAY callback.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(incomingHash))
        {
            return false;
        }

        var calculatedHash = ComputeHmacSha512(_settings.HashSecret, hashData);
        var expectedBytes = Encoding.ASCII.GetBytes(calculatedHash);
        var incomingBytes = Encoding.ASCII.GetBytes(incomingHash.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expectedBytes, incomingBytes);
    }

    /// <summary>
    /// Computes the HMAC-SHA512 hash representation of input data using the secret key.
    /// </summary>
    /// <param name="key">The secret key.</param>
    /// <param name="data">The data to hash.</param>
    /// <returns>Hex-encoded string of the calculated hash.</returns>
    private static string ComputeHmacSha512(string key, string data)
    {
        if (string.IsNullOrEmpty(key))
            return string.Empty;

        var keyBytes = Encoding.UTF8.GetBytes(key);
        var dataBytes = Encoding.UTF8.GetBytes(data);

        using var hmac = new HMACSHA512(keyBytes);
        var hashBytes = hmac.ComputeHash(dataBytes);
        return Convert.ToHexStringLower(hashBytes);
    }

    /// <summary>
    /// Maps standard VNPAY response codes to Vietnamese user-friendly messages.
    /// </summary>
    /// <param name="responseCode">The gateway response code.</param>
    /// <returns>Human-readable error description.</returns>
    private static string GetVnpayErrorMessage(string? responseCode)
    {
        return responseCode switch
        {
            "00" => "Giao dịch thành công.",
            "07" => "Trừ tiền thành công. Giao dịch bị nghi ngờ (liên quan tới lừa đảo, giao dịch bất thường).",
            "09" => "Thẻ/Tài khoản chưa đăng ký dịch vụ InternetBanking tại ngân hàng.",
            "10" => "Xác thực thông tin thẻ/tài khoản không đúng quá 3 lần.",
            "11" => "Đã hết hạn chờ thanh toán. Xin quý khách vui lòng thực hiện lại giao dịch.",
            "12" => "Thẻ/Tài khoản của quý khách bị khóa.",
            "13" => "Quý khách nhập sai mật khẩu xác thực giao dịch (OTP).",
            "24" => "Khách hàng hủy giao dịch.",
            "51" => "Tài khoản của quý khách không đủ số dư để thực hiện giao dịch.",
            "65" => "Tài khoản của Quý khách đã vượt quá hạn mức giao dịch trong ngày.",
            "75" => "Ngân hàng thanh toán đang bảo trì.",
            "79" => "Nhập sai mật khẩu thanh toán quá số lần quy định.",
            "97" => "Chữ ký không hợp lệ (Sai checksum).",
            _ => $"Giao dịch không thành công (Mã lỗi VNPAY: {responseCode ?? "N/A"})."
        };
    }
}

