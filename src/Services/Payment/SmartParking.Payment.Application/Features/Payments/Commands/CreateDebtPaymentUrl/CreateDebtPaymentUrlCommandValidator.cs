using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreateDebtPaymentUrl;

/// <summary>
/// Validator for CreateDebtPaymentUrlCommand.
/// Enforces business constraints using centralized PaymentMessages.
/// </summary>
public class CreateDebtPaymentUrlCommandValidator : AbstractValidator<CreateDebtPaymentUrlCommand>
{
    public CreateDebtPaymentUrlCommandValidator()
    {
        RuleFor(x => x.SessionId)
            .NotEmpty()
            .WithMessage(PaymentMessages.SessionIdRequired);

        RuleFor(x => x.LicensePlate)
            .NotEmpty()
            .WithMessage(PaymentMessages.LicensePlateRequired);

        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .WithMessage(PaymentMessages.DebtAmountMustBePositive);

        RuleFor(x => x.PaymentMethod)
            .Must(m => m == PaymentMethod.PayOs || m == PaymentMethod.Vnpay)
            .WithMessage(PaymentMessages.DebtPaymentMethodInvalid);
    }
}
