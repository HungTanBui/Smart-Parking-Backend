using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.DTOs;

/// <summary>
/// Data transfer object for a Payment Receipt.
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
    decimal Amount,
    PaymentMethod PaymentMethod,
    PaymentType PaymentType,
    ReceiptStatus Status,
    DateTime IssuedAtUtc,
    string? ParkingLotName,
    string? Notes,
    string ReceiptUrl)
{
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

