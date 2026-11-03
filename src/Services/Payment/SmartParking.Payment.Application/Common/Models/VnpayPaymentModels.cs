namespace SmartParking.Payment.Application.Common.Models;

/// <summary>
/// Model containing required parameters to generate a VNPAY payment gateway URL.
/// </summary>
public record VnpayPaymentRequest(
    string TransactionReference,
    decimal Amount,
    string OrderInfo,
    string IpAddress,
    DateTime CreatedDate,
    string? ReturnUrl = null);

/// <summary>
/// Result of validating a callback or IPN request from VNPAY.
/// </summary>
public record VnpayCallbackResult(
    bool IsSuccess,
    bool IsValidSignature,
    string TransactionReference,
    string? VnpayTransactionNo,
    decimal Amount,
    string? BankCode,
    string? BankTranNo,
    string? CardType,
    string? ResponseCode,
    string? TransactionStatus,
    DateTime? PayDate,
    string? ErrorMessage);

