using System.Text.Json.Serialization;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.DTOs;

/// <summary>
/// Data transfer object representing a payment transaction.
/// </summary>
public record PaymentTransactionDto(
    Guid Id,
    string TransactionReference,
    string? OrderReferenceId,
    Guid? UserId,
    decimal Amount,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] PaymentMethod PaymentMethod,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] PaymentType PaymentType,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] PaymentStatus Status,
    string OrderInfo,
    string? VnpayTransactionNo,
    string? BankCode,
    string? BankTranNo,
    string? CardType,
    string? VnpayResponseCode,
    DateTime? PayDate,
    string? FailureReason,
    DateTime CreatedAt,
    DateTime? UpdatedAt)
{
    /// <summary>
    /// Maps a PaymentTransaction entity to a PaymentTransactionDto.
    /// </summary>
    /// <param name="entity">Source entity.</param>
    /// <returns>Mapped DTO.</returns>
    public static PaymentTransactionDto FromEntity(PaymentTransaction entity)
    {
        return new PaymentTransactionDto(
            entity.Id,
            entity.TransactionReference,
            entity.OrderReferenceId,
            entity.UserId,
            entity.Amount,
            entity.PaymentMethod,
            entity.PaymentType,
            entity.Status,
            entity.OrderInfo,
            entity.VnpayTransactionNo,
            entity.BankCode,
            MaskBankTranNo(entity),
            entity.CardType,
            entity.VnpayResponseCode,
            entity.PayDate,
            entity.FailureReason,
            entity.CreatedAt,
            entity.UpdatedAt);
    }

    /// <summary>
    /// Card type written by wallet withdrawals, whose BankTranNo holds the customer's bank account number.
    /// </summary>
    public const string BankTransferCardType = "BANK_TRANSFER";

    private static string? MaskBankTranNo(PaymentTransaction entity)
    {
        if (string.IsNullOrEmpty(entity.BankTranNo) ||
            !string.Equals(entity.CardType, BankTransferCardType, StringComparison.OrdinalIgnoreCase))
        {
            return entity.BankTranNo;
        }

        // Withdrawals store the bank account number here; only the last 4 digits may leave the service.
        var value = entity.BankTranNo.Trim();
        return value.Length <= 4 ? new string('*', value.Length) : "****" + value[^4..];
    }
}

/// <summary>
/// Response returned after successfully generating a VNPAY payment gateway URL.
/// </summary>
public record CreatePaymentUrlResponseDto(
    Guid PaymentId,
    string TransactionReference,
    string PaymentUrl,
    decimal Amount,
    string OrderInfo);

/// <summary>
/// Response returned after successfully generating a PayOS payment gateway URL and QR code.
/// </summary>
public record CreatePayosPaymentUrlResponseDto(
    Guid PaymentId,
    long OrderCode,
    string TransactionReference,
    string PaymentUrl,
    string QrCode,
    decimal Amount,
    string OrderInfo,
    string PaymentLinkId);

/// <summary>
/// Response returned after successfully generating a debt settlement payment link/QR code.
/// </summary>
public record CreateDebtPaymentUrlResponseDto(
    Guid PaymentId,
    string TransactionReference,
    string PaymentUrl,
    string? QrCode,
    long? OrderCode,
    decimal Amount,
    string SessionId,
    PaymentMethod PaymentMethod);

/// <summary>
/// Response returned for VNPAY IPN webhook requests.
/// </summary>
public record VnpayIpnResponseDto(
    string RspCode,
    string Message);

/// <summary>
/// Response returned for PayOS webhook confirmation requests.
/// </summary>
public record PayosWebhookResponseDto(
    bool Success,
    string Message);

/// <summary>
/// Paginated list of payment transactions.
/// </summary>
public record PagedPaymentHistoryDto(
    IReadOnlyList<PaymentTransactionDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages = 0)
{
    /// <summary>
    /// Alias for Page to match frontend pagination property naming conventions.
    /// </summary>
    public int PageNumber => Page;
}
