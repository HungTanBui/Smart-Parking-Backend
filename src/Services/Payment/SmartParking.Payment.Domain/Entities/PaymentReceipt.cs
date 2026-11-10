using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Represents an electronic payment receipt for parking or wallet services.
/// </summary>
public class PaymentReceipt
{
    public Guid Id { get; private set; }
    public string ReceiptNumber { get; private set; } = string.Empty;
    public Guid PaymentId { get; private set; }
    public string? OrderReferenceId { get; private set; }
    public Guid? UserId { get; private set; }
    public string? PayerName { get; private set; }
    public string? LicensePlate { get; private set; }
    public decimal Amount { get; private set; }
    public PaymentMethod PaymentMethod { get; private set; }
    public PaymentType PaymentType { get; private set; }
    public ReceiptStatus Status { get; private set; }
    public DateTime IssuedAtUtc { get; private set; }
    public string? ParkingLotName { get; private set; }
    public string? Notes { get; private set; }

    // Navigation property
    public PaymentTransaction? PaymentTransaction { get; private set; }

    private PaymentReceipt() { }

    public static PaymentReceipt Create(
        string receiptNumber,
        Guid paymentId,
        string? orderReferenceId,
        Guid? userId,
        string? payerName,
        string? licensePlate,
        decimal amount,
        PaymentMethod paymentMethod,
        PaymentType paymentType,
        string? parkingLotName = null,
        string? notes = null)
    {
        if (string.IsNullOrWhiteSpace(receiptNumber))
            throw new ArgumentException("Receipt number cannot be empty.", nameof(receiptNumber));

        if (paymentId == Guid.Empty)
            throw new ArgumentException("PaymentId cannot be empty.", nameof(paymentId));

        if (amount <= 0)
            throw new ArgumentException("Amount must be greater than zero.", nameof(amount));

        return new PaymentReceipt
        {
            Id = Guid.NewGuid(),
            ReceiptNumber = receiptNumber.Trim(),
            PaymentId = paymentId,
            OrderReferenceId = orderReferenceId?.Trim(),
            UserId = userId,
            PayerName = payerName?.Trim(),
            LicensePlate = licensePlate?.Trim(),
            Amount = amount,
            PaymentMethod = paymentMethod,
            PaymentType = paymentType,
            Status = ReceiptStatus.Issued,
            IssuedAtUtc = DateTime.UtcNow,
            ParkingLotName = parkingLotName?.Trim(),
            Notes = notes?.Trim()
        };
    }

    public void Cancel(string reason)
    {
        Status = ReceiptStatus.Cancelled;
        Notes = string.IsNullOrWhiteSpace(Notes) ? reason : $"{Notes} | Cancel reason: {reason}";
    }
}

