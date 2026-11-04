using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;

/// <summary>
/// Validator for CreateVnpayPaymentUrlCommand.
/// </summary>
public class CreateVnpayPaymentUrlValidator : AbstractValidator<CreateVnpayPaymentUrlCommand>
{
    /// <summary>
    /// Initializes validation rules for CreateVnpayPaymentUrlCommand.
    /// </summary>
    public CreateVnpayPaymentUrlValidator()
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

