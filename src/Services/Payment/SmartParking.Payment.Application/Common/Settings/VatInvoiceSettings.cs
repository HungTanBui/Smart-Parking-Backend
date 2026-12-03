using SmartParking.Payment.Domain.Common;

namespace SmartParking.Payment.Application.Common.Settings;

/// <summary>
/// Configuration settings for electronic VAT invoices and tax calculation.
/// Bound from the <c>VatInvoice</c> configuration section.
/// </summary>
public class VatInvoiceSettings
{
    public const string SectionName = "VatInvoice";

    public string SellerName { get; set; } = "CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM";
    public string SellerTaxCode { get; set; } = "0318999888";
    public string SellerAddress { get; set; } = "Khu Công Nghệ Cao, TP. Thủ Đức, TP. Hồ Chí Minh";
    public string SellerPhone { get; set; } = "1900 8888";
    public string DefaultSerial { get; set; } = "1C26TMM";
    public string IndividualSerial { get; set; } = "1C26TML";
    public decimal DefaultVatRate { get; set; } = VatCalculator.StandardVatRate;
}
