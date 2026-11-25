using System.Text.RegularExpressions;
using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;

/// <summary>
/// Validator for <see cref="CreateVatInvoiceCommand"/> enforcing classification-specific requirements
/// for corporate vs individual VAT invoices.
/// </summary>
public class CreateVatInvoiceCommandValidator : AbstractValidator<CreateVatInvoiceCommand>
{
    private static readonly Regex TaxCodeRegex = new(@"^[0-9]{10}(-[0-9]{3})?$", RegexOptions.Compiled, TimeSpan.FromMilliseconds(250));
    private static readonly Regex VietnamPhoneRegex = new(@"^(0|\+84)[0-9]{9}$", RegexOptions.Compiled, TimeSpan.FromMilliseconds(250));
    private static readonly Regex CitizenIdRegex = new(@"^[0-9]{12}$", RegexOptions.Compiled, TimeSpan.FromMilliseconds(250));

    /// <summary>
    /// Initializes conditional validation rules based on <see cref="InvoiceType"/>.
    /// </summary>
    public CreateVatInvoiceCommandValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage("Mã giao dịch thanh toán không được để trống.");

        RuleFor(x => x.InvoiceType)
            .IsInEnum()
            .WithMessage(PaymentMessages.InvoiceTypeInvalid);

        RuleFor(x => x.BuyerEmail)
            .NotEmpty()
            .WithMessage(PaymentMessages.BuyerEmailRequired)
            .EmailAddress()
            .WithMessage(PaymentMessages.BuyerEmailInvalid);

        RuleFor(x => x.BuyerName)
            .MaximumLength(200)
            .WithMessage("Tên người mua không vượt quá 200 ký tự.")
            .When(x => !string.IsNullOrWhiteSpace(x.BuyerName));

        // Corporate buyer validation rules
        When(x => x.InvoiceType == InvoiceType.Corporate, () =>
        {
            RuleFor(x => x.BuyerCompanyName)
                .NotEmpty()
                .WithMessage(PaymentMessages.BuyerCompanyNameRequired)
                .MaximumLength(255)
                .WithMessage("Tên công ty không vượt quá 255 ký tự.");

            RuleFor(x => x.BuyerTaxCode)
                .NotEmpty()
                .WithMessage(PaymentMessages.BuyerTaxCodeRequired)
                .Must(code => !string.IsNullOrWhiteSpace(code) && TaxCodeRegex.IsMatch(code.Trim()))
                .WithMessage(PaymentMessages.BuyerTaxCodeInvalid);

            RuleFor(x => x.BuyerAddress)
                .NotEmpty()
                .WithMessage(PaymentMessages.BuyerAddressRequired)
                .MaximumLength(500)
                .WithMessage("Địa chỉ công ty không vượt quá 500 ký tự.");
        });

        // Individual buyer validation rules
        When(x => x.InvoiceType == InvoiceType.Individual, () =>
        {
            RuleFor(x => x.BuyerPhone)
                .NotEmpty()
                .WithMessage(PaymentMessages.BuyerPhoneRequired)
                .Must(IsValidVietnamPhone)
                .WithMessage(PaymentMessages.BuyerPhoneInvalid);
        });

        RuleFor(x => x.BuyerPhone)
            .Must(phone => string.IsNullOrWhiteSpace(phone) || IsValidVietnamPhone(phone))
            .WithMessage(PaymentMessages.BuyerPhoneInvalid)
            .When(x => x.InvoiceType == InvoiceType.Corporate);

        RuleFor(x => x.BuyerCitizenId)
            .Must(cccd => string.IsNullOrWhiteSpace(cccd) || CitizenIdRegex.IsMatch(cccd.Trim()))
            .WithMessage(PaymentMessages.BuyerCitizenIdInvalid);
    }

    private static bool IsValidVietnamPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return false;
        }

        var normalized = phone.Replace(" ", "").Replace("-", "").Trim();
        return VietnamPhoneRegex.IsMatch(normalized);
    }
}
