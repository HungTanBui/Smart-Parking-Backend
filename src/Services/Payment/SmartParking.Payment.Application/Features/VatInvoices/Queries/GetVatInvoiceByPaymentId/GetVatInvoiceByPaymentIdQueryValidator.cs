using FluentValidation;

namespace SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;

/// <summary>
/// Validator for GetVatInvoiceByPaymentIdQuery.
/// </summary>
public class GetVatInvoiceByPaymentIdQueryValidator : AbstractValidator<GetVatInvoiceByPaymentIdQuery>
{
    public GetVatInvoiceByPaymentIdQueryValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage("Mã giao dịch thanh toán không được để trống.");
    }
}

