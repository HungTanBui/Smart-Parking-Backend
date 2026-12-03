using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Represents an electronic Value-Added Tax (VAT) invoice compliant with Vietnamese tax regulations
/// for either corporate buyers or individual/retail buyers.
/// </summary>
public class VatInvoice
{
    public Guid Id { get; private set; }
    public string InvoiceNumber { get; private set; } = string.Empty;
    public string InvoiceSerial { get; private set; } = string.Empty;
    public InvoiceType InvoiceType { get; private set; } = InvoiceType.Corporate;
    public Guid PaymentId { get; private set; }
    public Guid? ReceiptId { get; private set; }
    public Guid? UserId { get; private set; }

    // Seller information
    public string SellerName { get; private set; } = string.Empty;
    public string SellerTaxCode { get; private set; } = string.Empty;
    public string SellerAddress { get; private set; } = string.Empty;
    public string SellerPhone { get; private set; } = string.Empty;

    // Buyer information
    public string? BuyerCompanyName { get; private set; }
    public string? BuyerTaxCode { get; private set; }
    public string? BuyerAddress { get; private set; }
    public string BuyerEmail { get; private set; } = string.Empty;
    public string? BuyerName { get; private set; }
    public string? BuyerPhone { get; private set; }
    public string? BuyerCitizenId { get; private set; }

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

    /// <summary>
    /// Creates and validates a new electronic VAT invoice entity for corporate or individual buyers.
    /// </summary>
    /// <param name="invoiceNumber">Zero-padded sequential invoice number.</param>
    /// <param name="invoiceSerial">Invoice template serial code (e.g., 1C26TMM or 1C26TML).</param>
    /// <param name="paymentId">Associated completed payment transaction ID.</param>
    /// <param name="receiptId">Optional associated payment receipt ID.</param>
    /// <param name="userId">Optional owner or actor user ID.</param>
    /// <param name="sellerName">Seller legal entity name.</param>
    /// <param name="sellerTaxCode">Seller tax code.</param>
    /// <param name="sellerAddress">Seller business address.</param>
    /// <param name="sellerPhone">Seller contact phone.</param>
    /// <param name="buyerCompanyName">Corporate buyer legal name (required for Corporate; ignored for Individual).</param>
    /// <param name="buyerTaxCode">Corporate buyer tax code (required for Corporate; ignored for Individual).</param>
    /// <param name="buyerAddress">Corporate buyer registered address (required for Corporate; ignored for Individual).</param>
    /// <param name="buyerEmail">Recipient email address for electronic invoice delivery.</param>
    /// <param name="buyerName">Optional buyer or representative full name.</param>
    /// <param name="totalAmount">Tax-inclusive payment amount in VND.</param>
    /// <param name="vatRate">Applied VAT rate (e.g., 0.10).</param>
    /// <param name="amountInWords">Total amount expressed in Vietnamese words.</param>
    /// <param name="invoiceType">Buyer classification (Corporate or Individual).</param>
    /// <param name="buyerPhone">Buyer phone number (required for Individual).</param>
    /// <param name="buyerCitizenId">Optional 12-digit Vietnamese citizen ID (CCCD) for business travel reimbursement.</param>
    /// <returns>A validated <see cref="VatInvoice"/> instance in <see cref="VatInvoiceStatus.Issued"/> state.</returns>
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
        string? buyerCompanyName,
        string? buyerTaxCode,
        string? buyerAddress,
        string buyerEmail,
        string? buyerName,
        decimal totalAmount,
        decimal vatRate,
        string amountInWords,
        InvoiceType invoiceType = InvoiceType.Corporate,
        string? buyerPhone = null,
        string? buyerCitizenId = null)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber))
            throw new ArgumentException("Invoice number cannot be empty.", nameof(invoiceNumber));

        if (string.IsNullOrWhiteSpace(invoiceSerial))
            throw new ArgumentException("Invoice serial cannot be empty.", nameof(invoiceSerial));

        if (paymentId == Guid.Empty)
            throw new ArgumentException("PaymentId cannot be empty.", nameof(paymentId));

        if (!Enum.IsDefined(invoiceType))
            throw new ArgumentException("Invalid invoice type.", nameof(invoiceType));

        if (totalAmount <= 0)
            throw new ArgumentException("Total amount must be greater than zero.", nameof(totalAmount));

        if (string.IsNullOrWhiteSpace(buyerEmail))
            throw new ArgumentException("Buyer email cannot be empty.", nameof(buyerEmail));

        string? normalizedCompany = null;
        string? normalizedTaxCode = null;
        string? normalizedAddress = null;
        var normalizedPhone = NormalizeOptional(buyerPhone);
        string? normalizedCitizenId = null;

        if (invoiceType == InvoiceType.Corporate)
        {
            if (string.IsNullOrWhiteSpace(buyerCompanyName))
                throw new ArgumentException("Buyer company name cannot be empty.", nameof(buyerCompanyName));

            if (string.IsNullOrWhiteSpace(buyerTaxCode))
                throw new ArgumentException("Buyer tax code cannot be empty.", nameof(buyerTaxCode));

            if (string.IsNullOrWhiteSpace(buyerAddress))
                throw new ArgumentException("Buyer address cannot be empty.", nameof(buyerAddress));

            normalizedCompany = buyerCompanyName.Trim();
            normalizedTaxCode = buyerTaxCode.Trim();
            normalizedAddress = buyerAddress.Trim();
        }
        else
        {
            if (string.IsNullOrWhiteSpace(normalizedPhone))
                throw new ArgumentException("Buyer phone cannot be empty for individual invoices.", nameof(buyerPhone));

            var cleanCitizenId = NormalizeOptional(buyerCitizenId);
            if (!string.IsNullOrEmpty(cleanCitizenId))
            {
                if (cleanCitizenId.Length != 12 || !cleanCitizenId.All(char.IsAsciiDigit))
                    throw new ArgumentException("Buyer citizen ID (CCCD) must consist of exactly 12 digits.", nameof(buyerCitizenId));

                normalizedCitizenId = cleanCitizenId;
            }
        }

        var (preTax, effectiveVatRate, vatAmount) = VatCalculator.CalculateInclusive(totalAmount, vatRate);
        var now = DateTime.UtcNow;

        return new VatInvoice
        {
            Id = Guid.NewGuid(),
            InvoiceNumber = invoiceNumber.Trim(),
            InvoiceSerial = invoiceSerial.Trim(),
            InvoiceType = invoiceType,
            PaymentId = paymentId,
            ReceiptId = receiptId,
            UserId = userId,
            SellerName = sellerName.Trim(),
            SellerTaxCode = sellerTaxCode.Trim(),
            SellerAddress = sellerAddress.Trim(),
            SellerPhone = sellerPhone.Trim(),
            BuyerCompanyName = normalizedCompany,
            BuyerTaxCode = normalizedTaxCode,
            BuyerAddress = normalizedAddress,
            BuyerEmail = buyerEmail.Trim(),
            BuyerName = NormalizeOptional(buyerName),
            BuyerPhone = normalizedPhone,
            BuyerCitizenId = normalizedCitizenId,
            PreTaxAmount = preTax,
            VatRate = effectiveVatRate,
            VatAmount = vatAmount,
            TotalAmount = totalAmount,
            AmountInWords = amountInWords.Trim(),
            Status = VatInvoiceStatus.Issued,
            IssuedAtUtc = now,
            CreatedAtUtc = now
        };
    }

    /// <summary>
    /// Marks the electronic VAT invoice as cancelled.
    /// </summary>
    public void Cancel()
    {
        Status = VatInvoiceStatus.Cancelled;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
