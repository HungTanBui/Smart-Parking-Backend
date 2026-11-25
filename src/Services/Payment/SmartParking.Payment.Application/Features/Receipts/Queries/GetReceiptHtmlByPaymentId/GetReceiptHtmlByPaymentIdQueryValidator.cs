using FluentValidation;

namespace SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;

/// <summary>
/// Validator for GetReceiptHtmlByPaymentIdQuery.
/// </summary>
public class GetReceiptHtmlByPaymentIdQueryValidator : AbstractValidator<GetReceiptHtmlByPaymentIdQuery>
{
    public GetReceiptHtmlByPaymentIdQueryValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage("Mã giao dịch thanh toán không được để trống.");
    }
}

