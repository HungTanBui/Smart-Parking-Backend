using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Represents an electronic payment receipt for parking or wallet services.
/// Service payments include a VAT breakdown, whereas wallet top-ups carry zero VAT.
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
    public decimal PreTaxAmount { get; private set; }
    public decimal VatRate { get; private set; }
    public decimal VatAmount { get; private set; }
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

    /// <summary>
    /// Creates an issued payment receipt with automatic 10% VAT calculation for service payments
    /// and 0% VAT for wallet top-up transactions.
    /// </summary>
    /// <param name="receiptNumber">Formatted receipt number.</param>
    /// <param name="paymentId">Payment transaction ID.</param>
    /// <param name="orderReferenceId">Optional order reference ID.</param>
    /// <param name="userId">Optional payer user ID.</param>
    /// <param name="payerName">Optional payer display name.</param>
    /// <param name="licensePlate">Optional vehicle license plate.</param>
    /// <param name="amount">Total payment amount in VND.</param>
    /// <param name="paymentMethod">Payment method used.</param>
    /// <param name="paymentType">Business payment type.</param>
    /// <param name="parkingLotName">Optional parking lot name.</param>
    /// <param name="notes">Optional receipt notes.</param>
    /// <param name="vatRate">Optional override VAT rate; defaults to 0 for <see cref="PaymentType.WalletTopup"/> and 0.10 otherwise.</param>
    /// <returns>A newly issued <see cref="PaymentReceipt"/>.</returns>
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
        string? notes = null,
        decimal? vatRate = null)
    {
        if (string.IsNullOrWhiteSpace(receiptNumber))
            throw new ArgumentException("Receipt number cannot be empty.", nameof(receiptNumber));

        if (paymentId == Guid.Empty)
            throw new ArgumentException("PaymentId cannot be empty.", nameof(paymentId));

        if (amount <= 0)
            throw new ArgumentException("Amount must be greater than zero.", nameof(amount));

        var effectiveRequestedRate = paymentType == PaymentType.WalletTopup
            ? 0m
            : (vatRate ?? VatCalculator.StandardVatRate);

        var (preTax, effectiveVatRate, vatAmount) = VatCalculator.CalculateInclusive(amount, effectiveRequestedRate);

        return new PaymentReceipt
        {
            Id = Guid.NewGuid(),
            ReceiptNumber = receiptNumber.Trim(),
            PaymentId = paymentId,
            OrderReferenceId = orderReferenceId?.Trim(),
            UserId = userId,
            PayerName = payerName?.Trim(),
            LicensePlate = licensePlate?.Trim(),
            PreTaxAmount = preTax,
            VatRate = effectiveVatRate,
            VatAmount = vatAmount,
            Amount = amount,
            PaymentMethod = paymentMethod,
            PaymentType = paymentType,
            Status = ReceiptStatus.Issued,
            IssuedAtUtc = DateTime.UtcNow,
            ParkingLotName = parkingLotName?.Trim(),
            Notes = notes?.Trim()
        };
    }

    /// <summary>
    /// Voids the payment receipt and appends the cancellation reason to notes.
    /// </summary>
    /// <param name="reason">Audit reason for cancelling the receipt.</param>
    public void Cancel(string reason)
    {
        Status = ReceiptStatus.Cancelled;
        Notes = string.IsNullOrWhiteSpace(Notes) ? reason : $"{Notes} | Cancel reason: {reason}";
    }
}
