using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Validation;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreatePayosPaymentUrl;

/// <summary>
/// Validator for CreatePayosPaymentUrlCommand.
/// </summary>
public class CreatePayosPaymentUrlValidator : AbstractValidator<CreatePayosPaymentUrlCommand>
{
    /// <summary>
    /// Initializes validation rules for CreatePayosPaymentUrlCommand.
    /// </summary>
    /// <param name="returnUrlPolicy">Policy for allowed return/cancel URLs.</param>
    public CreatePayosPaymentUrlValidator(IReturnUrlPolicy returnUrlPolicy)
    {
        RuleFor(x => x.Amount)
            .MustBeVndAmount(PaymentRuleExtensions.MinGatewayAmount, PaymentMessages.GatewayAmountTooSmall);

        RuleFor(x => x.ReturnUrl)
            .MustBeAllowedReturnUrl(returnUrlPolicy);

        RuleFor(x => x.CancelUrl)
            .MustBeAllowedReturnUrl(returnUrlPolicy);

        RuleFor(x => x.OrderInfo)
            .NotEmpty()
            .WithMessage(PaymentMessages.OrderInfoRequired)
            .MaximumLength(255)
            .WithMessage(PaymentMessages.OrderInfoMaxLength);
    }
}

