using FluentValidation;

namespace SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptByPaymentId;

/// <summary>
/// Validator for GetReceiptByPaymentIdQuery.
/// </summary>
public class GetReceiptByPaymentIdQueryValidator : AbstractValidator<GetReceiptByPaymentIdQuery>
{
    public GetReceiptByPaymentIdQueryValidator()
    {
        RuleFor(x => x.PaymentId)
            .NotEmpty()
            .WithMessage("Mã giao dịch thanh toán không được để trống.");
    }
}

