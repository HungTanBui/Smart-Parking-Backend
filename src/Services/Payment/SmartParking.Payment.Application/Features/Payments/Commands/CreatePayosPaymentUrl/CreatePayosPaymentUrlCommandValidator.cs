using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreatePayosPaymentUrl;

/// <summary>
/// Validator for CreatePayosPaymentUrlCommand.
/// </summary>
public class CreatePayosPaymentUrlValidator : AbstractValidator<CreatePayosPaymentUrlCommand>
{
    /// <summary>
    /// Initializes validation rules for CreatePayosPaymentUrlCommand.
    /// </summary>
    public CreatePayosPaymentUrlValidator()
    {
        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .WithMessage(PaymentMessages.PaymentAmountMustBePositive);

        RuleFor(x => x.OrderInfo)
            .NotEmpty()
            .WithMessage(PaymentMessages.OrderInfoRequired)
            .MaximumLength(255)
            .WithMessage(PaymentMessages.OrderInfoMaxLength);
    }
}

