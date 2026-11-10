using FluentValidation;

namespace SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceHtmlByPaymentId;

/// <summary>
/// Validator for GetVatInvoiceHtmlByPaymentIdQuery.
/// </summary>
public class GetVatInvoiceHtmlByPaymentIdQueryValidator : AbstractValidator<GetVatInvoiceHtmlByPaymentIdQuery>
{
    public GetVatInvoiceHtmlByPaymentIdQueryValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage("Mã giao dịch thanh toán không được để trống.");
    }
}

