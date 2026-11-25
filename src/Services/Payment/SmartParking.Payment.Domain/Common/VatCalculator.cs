namespace SmartParking.Payment.Domain.Common;

/// <summary>
/// Provides shared tax-inclusive VAT calculation logic rounded to whole Vietnamese Dong (VND).
/// </summary>
public static class VatCalculator
{
    /// <summary>
    /// Standard Vietnamese Value-Added Tax rate (10%).
    /// </summary>
    public const decimal StandardVatRate = 0.10m;

    /// <summary>
    /// Splits a tax-inclusive total VND amount into pre-tax amount and VAT amount so that
    /// <c>PreTaxAmount + VatAmount == totalAmount</c> with integer VND precision.
    /// </summary>
    /// <param name="totalAmount">Total tax-inclusive payment amount in VND.</param>
    /// <param name="vatRate">Applied VAT rate (e.g., 0.10 for 10%, or 0 for non-VAT items).</param>
    /// <returns>Tuple of (PreTaxAmount, EffectiveVatRate, VatAmount).</returns>
    public static (decimal PreTaxAmount, decimal EffectiveRate, decimal VatAmount) CalculateInclusive(
        decimal totalAmount,
        decimal vatRate)
    {
        if (totalAmount <= 0m)
        {
            throw new ArgumentException("Total amount must be greater than zero.", nameof(totalAmount));
        }

        if (vatRate < 0m || vatRate > 1m)
        {
            throw new ArgumentException("VAT rate must be between 0 and 1.", nameof(vatRate));
        }

        if (vatRate == 0m)
        {
            return (Math.Round(totalAmount, 0, MidpointRounding.AwayFromZero), 0m, 0m);
        }

        var preTax = Math.Round(totalAmount / (1m + vatRate), 0, MidpointRounding.AwayFromZero);
        var vatAmount = totalAmount - preTax;
        return (preTax, vatRate, vatAmount);
    }
}
