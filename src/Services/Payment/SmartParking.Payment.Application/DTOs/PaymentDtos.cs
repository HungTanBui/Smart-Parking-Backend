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
    decimal Amount,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] PaymentType PaymentType,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] PaymentStatus Status,
    string OrderInfo,
    string? BankCode,
    string? CardType,
    string? FailureReason,
    DateTime CreatedAt,
    DateTime? PayDate = null)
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
            entity.Amount,
            entity.PaymentType,
            entity.Status,
            entity.OrderInfo,
            entity.BankCode,
            entity.CardType,
            entity.FailureReason,
            entity.CreatedAt,
            entity.PayDate);
    }
}

/// <summary>
/// Response returned after successfully generating a VNPAY payment gateway URL.
/// </summary>
public record CreatePaymentUrlResponseDto(
    Guid PaymentId,
    string PaymentUrl);

/// <summary>
/// Response returned after successfully generating a PayOS payment gateway URL and QR code.
/// </summary>
public record CreatePayosPaymentUrlResponseDto(
    Guid PaymentId,
    long OrderCode,
    string PaymentUrl);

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
    int TotalPages = 0);
