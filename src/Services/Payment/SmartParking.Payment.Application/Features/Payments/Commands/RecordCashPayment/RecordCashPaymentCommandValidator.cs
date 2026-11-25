using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Validation;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.Payments.Commands.RecordCashPayment;

/// <summary>
/// Shape checks for <see cref="RecordCashPaymentCommand"/>; business rules live in the handler.
/// </summary>
public class RecordCashPaymentCommandValidator : AbstractValidator<RecordCashPaymentCommand>
{
    /// <summary>
    /// Initializes validation rules.
    /// </summary>
    public RecordCashPaymentCommandValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty().WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.OrderReferenceId)
            .NotEmpty().WithMessage(PaymentMessages.CashOrderReferenceRequired)
            .MaximumLength(100).WithMessage(PaymentMessages.CashOrderReferenceRequired);

        RuleFor(x => x.OrderReferenceId)
            .Must(id => Guid.TryParse(id, out _))
            .When(x => x.PaymentType == PaymentType.BookingDeposit && !string.IsNullOrEmpty(x.OrderReferenceId))
            .WithMessage(PaymentMessages.BookingNotFound);

        RuleFor(x => x.PaymentType)
            .Must(t => t is PaymentType.BookingDeposit or PaymentType.SessionFee)
            .WithMessage(PaymentMessages.CashPaymentTypeInvalid);

        RuleFor(x => x.LotId).NotEmpty().WithMessage(PaymentMessages.CashLotRequired);

        RuleFor(x => x.Amount)
            .MustBeVndAmount(1, PaymentMessages.PaymentAmountMustBePositive);

        RuleFor(x => x.Note).MaximumLength(200).WithMessage(PaymentMessages.CashNoteTooLong);
    }
}
