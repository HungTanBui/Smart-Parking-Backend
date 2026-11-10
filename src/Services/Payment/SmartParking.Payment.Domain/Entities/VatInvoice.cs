using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Represents an electronic Value-Added Tax (VAT) invoice compliant with Vietnamese tax regulations.
/// </summary>
public class VatInvoice
{
    public Guid Id { get; private set; }
    public string InvoiceNumber { get; private set; } = string.Empty;
    public string InvoiceSerial { get; private set; } = string.Empty;
    public Guid PaymentId { get; private set; }
    public Guid? ReceiptId { get; private set; }
    public Guid? UserId { get; private set; }

    // Seller information
    public string SellerName { get; private set; } = string.Empty;
    public string SellerTaxCode { get; private set; } = string.Empty;
    public string SellerAddress { get; private set; } = string.Empty;
    public string SellerPhone { get; private set; } = string.Empty;

    // Buyer information
    public string BuyerCompanyName { get; private set; } = string.Empty;
    public string BuyerTaxCode { get; private set; } = string.Empty;
    public string BuyerAddress { get; private set; } = string.Empty;
    public string BuyerEmail { get; private set; } = string.Empty;
    public string? BuyerName { get; private set; }

    // Financial breakdown
    public decimal PreTaxAmount { get; private set; }
    public decimal VatRate { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public string AmountInWords { get; private set; } = string.Empty;

    public VatInvoiceStatus Status { get; private set; }
    public DateTime IssuedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    // Navigation properties
    public PaymentTransaction? PaymentTransaction { get; private set; }
    public PaymentReceipt? PaymentReceipt { get; private set; }

    private VatInvoice() { }

    public static VatInvoice Create(
        string invoiceNumber,
        string invoiceSerial,
        Guid paymentId,
        Guid? receiptId,
        Guid? userId,
        string sellerName,
        string sellerTaxCode,
        string sellerAddress,
        string sellerPhone,
        string buyerCompanyName,
        string buyerTaxCode,
        string buyerAddress,
        string buyerEmail,
        string? buyerName,
        decimal totalAmount,
        decimal vatRate,
        string amountInWords)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber))
            throw new ArgumentException("Invoice number cannot be empty.", nameof(invoiceNumber));

        if (string.IsNullOrWhiteSpace(invoiceSerial))
            throw new ArgumentException("Invoice serial cannot be empty.", nameof(invoiceSerial));

        if (paymentId == Guid.Empty)
            throw new ArgumentException("PaymentId cannot be empty.", nameof(paymentId));

        if (totalAmount <= 0)
            throw new ArgumentException("Total amount must be greater than zero.", nameof(totalAmount));

        if (string.IsNullOrWhiteSpace(buyerCompanyName))
            throw new ArgumentException("Buyer company name cannot be empty.", nameof(buyerCompanyName));

        if (string.IsNullOrWhiteSpace(buyerTaxCode))
            throw new ArgumentException("Buyer tax code cannot be empty.", nameof(buyerTaxCode));

        if (string.IsNullOrWhiteSpace(buyerAddress))
            throw new ArgumentException("Buyer address cannot be empty.", nameof(buyerAddress));

        if (string.IsNullOrWhiteSpace(buyerEmail))
            throw new ArgumentException("Buyer email cannot be empty.", nameof(buyerEmail));

        // Calculate tax breakdown
        var preTax = Math.Round(totalAmount / (1m + vatRate), 2, MidpointRounding.AwayFromZero);
        var vatAmount = totalAmount - preTax;

        var now = DateTime.UtcNow;
        return new VatInvoice
        {
            Id = Guid.NewGuid(),
            InvoiceNumber = invoiceNumber.Trim(),
            InvoiceSerial = invoiceSerial.Trim(),
            PaymentId = paymentId,
            ReceiptId = receiptId,
            UserId = userId,
            SellerName = sellerName.Trim(),
            SellerTaxCode = sellerTaxCode.Trim(),
            SellerAddress = sellerAddress.Trim(),
            SellerPhone = sellerPhone.Trim(),
            BuyerCompanyName = buyerCompanyName.Trim(),
            BuyerTaxCode = buyerTaxCode.Trim(),
            BuyerAddress = buyerAddress.Trim(),
            BuyerEmail = buyerEmail.Trim(),
            BuyerName = buyerName?.Trim(),
            PreTaxAmount = preTax,
            VatRate = vatRate,
            VatAmount = vatAmount,
            TotalAmount = totalAmount,
            AmountInWords = amountInWords.Trim(),
            Status = VatInvoiceStatus.Issued,
            IssuedAtUtc = now,
            CreatedAtUtc = now
        };
    }

    public void Cancel()
    {
        Status = VatInvoiceStatus.Cancelled;
    }
}

