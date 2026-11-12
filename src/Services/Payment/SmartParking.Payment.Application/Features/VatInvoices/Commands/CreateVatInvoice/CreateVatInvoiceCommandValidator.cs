using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;

/// <summary>
/// Validator for CreateVatInvoiceCommand enforcing Vietnamese tax code format and required invoice details.
/// </summary>
public class CreateVatInvoiceCommandValidator : AbstractValidator<CreateVatInvoiceCommand>
{
    private static readonly Regex TaxCodeRegex = new(@"^[0-9]{10}(-[0-9]{3})?$", RegexOptions.Compiled, TimeSpan.FromMilliseconds(250));

    public CreateVatInvoiceCommandValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage("Mã giao dịch thanh toán không được để trống.");

        RuleFor(x => x.BuyerCompanyName)
            .NotEmpty()
            .WithMessage(PaymentMessages.BuyerCompanyNameRequired);

        RuleFor(x => x.BuyerTaxCode)
            .NotEmpty()
            .WithMessage(PaymentMessages.BuyerTaxCodeRequired)
            .Must(code => !string.IsNullOrWhiteSpace(code) && TaxCodeRegex.IsMatch(code.Trim()))
            .WithMessage(PaymentMessages.BuyerTaxCodeInvalid);

        RuleFor(x => x.BuyerAddress)
            .NotEmpty()
            .WithMessage(PaymentMessages.BuyerAddressRequired);

        RuleFor(x => x.BuyerEmail)
            .NotEmpty()
            .WithMessage(PaymentMessages.BuyerEmailRequired)
            .EmailAddress()
            .WithMessage(PaymentMessages.BuyerEmailInvalid);

        RuleFor(x => x.VatRate)
            .Must(rate => !rate.HasValue || (rate.Value >= 0m && rate.Value <= 1m))
            .WithMessage(PaymentMessages.VatRateInvalid);
    }
}

