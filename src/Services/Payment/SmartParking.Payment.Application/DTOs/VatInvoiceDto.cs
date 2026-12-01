using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.DTOs;

/// <summary>
/// Data transfer object for an Electronic VAT Invoice (Corporate or Individual).
/// </summary>
public record VatInvoiceDto(
    Guid Id,
    string InvoiceNumber,
    string InvoiceSerial,
    InvoiceType InvoiceType,
    string SellerName,
    string SellerTaxCode,
    string SellerAddress,
    string SellerPhone,
    string? BuyerCompanyName,
    string? BuyerTaxCode,
    string? BuyerAddress,
    string BuyerEmail,
    string? BuyerName,
    string? BuyerPhone,
    string? BuyerCitizenId,
    decimal PreTaxAmount,
    decimal VatRate,
    decimal VatAmount,
    decimal TotalAmount,
    string AmountInWords,
    VatInvoiceStatus Status,
    DateTime IssuedAtUtc)
{
    /// <summary>
    /// Projects a <see cref="VatInvoice"/> domain entity to a <see cref="VatInvoiceDto"/> with masked citizen ID.
    /// </summary>
    /// <param name="invoice">Domain VAT invoice entity.</param>
    /// <returns>Mapped VAT invoice DTO.</returns>
    public static VatInvoiceDto FromEntity(VatInvoice invoice)
    {
        return new VatInvoiceDto(
            Id: invoice.Id,
            InvoiceNumber: invoice.InvoiceNumber,
            InvoiceSerial: invoice.InvoiceSerial,
            InvoiceType: invoice.InvoiceType,
            SellerName: invoice.SellerName,
            SellerTaxCode: invoice.SellerTaxCode,
            SellerAddress: invoice.SellerAddress,
            SellerPhone: invoice.SellerPhone,
            BuyerCompanyName: invoice.BuyerCompanyName,
            BuyerTaxCode: invoice.BuyerTaxCode,
            BuyerAddress: invoice.BuyerAddress,
            BuyerEmail: invoice.BuyerEmail,
            BuyerName: invoice.BuyerName,
            BuyerPhone: invoice.BuyerPhone,
            BuyerCitizenId: PiiMasker.MaskCitizenId(invoice.BuyerCitizenId),
            PreTaxAmount: invoice.PreTaxAmount,
            VatRate: invoice.VatRate,
            VatAmount: invoice.VatAmount,
            TotalAmount: invoice.TotalAmount,
            AmountInWords: invoice.AmountInWords,
            Status: invoice.Status,
            IssuedAtUtc: invoice.IssuedAtUtc);
    }
}
