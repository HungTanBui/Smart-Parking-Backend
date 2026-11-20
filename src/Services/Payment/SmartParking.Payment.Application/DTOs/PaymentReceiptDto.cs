using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.DTOs;

/// <summary>
/// Data transfer object for a Payment Receipt with 10% VAT breakdown on service payments
/// and 0% VAT on wallet top-ups.
/// </summary>
public record PaymentReceiptDto(
    Guid Id,
    string ReceiptNumber,
    Guid PaymentId,
    string TransactionReference,
    string? OrderReferenceId,
    Guid? UserId,
    string? PayerName,
    string? LicensePlate,
    decimal PreTaxAmount,
    decimal VatRate,
    decimal VatAmount,
    decimal Amount,
    PaymentMethod PaymentMethod,
    PaymentType PaymentType,
    ReceiptStatus Status,
    DateTime IssuedAtUtc,
    string? ParkingLotName,
    string? Notes,
    string ReceiptUrl)
{
    /// <summary>
    /// Projects a <see cref="PaymentReceipt"/> domain entity to a <see cref="PaymentReceiptDto"/>.
    /// </summary>
    /// <param name="receipt">Domain receipt entity.</param>
    /// <param name="transactionReference">Payment gateway or internal transaction reference.</param>
    /// <param name="baseUrl">Optional API prefix for building the printable HTML URL.</param>
    /// <returns>Mapped receipt DTO.</returns>
    public static PaymentReceiptDto FromEntity(PaymentReceipt receipt, string transactionReference, string? baseUrl = null)
    {
        var prefix = string.IsNullOrWhiteSpace(baseUrl) ? "/api/v1/payments" : baseUrl.TrimEnd('/');
        var url = $"{prefix}/{receipt.PaymentId}/receipt/html";

        return new PaymentReceiptDto(
            Id: receipt.Id,
            ReceiptNumber: receipt.ReceiptNumber,
            PaymentId: receipt.PaymentId,
            TransactionReference: transactionReference,
            OrderReferenceId: receipt.OrderReferenceId,
            UserId: receipt.UserId,
            PayerName: receipt.PayerName,
            LicensePlate: receipt.LicensePlate,
            PreTaxAmount: receipt.PreTaxAmount,
            VatRate: receipt.VatRate,
            VatAmount: receipt.VatAmount,
            Amount: receipt.Amount,
            PaymentMethod: receipt.PaymentMethod,
            PaymentType: receipt.PaymentType,
            Status: receipt.Status,
            IssuedAtUtc: receipt.IssuedAtUtc,
            ParkingLotName: receipt.ParkingLotName,
            Notes: receipt.Notes,
            ReceiptUrl: url);
    }
}
