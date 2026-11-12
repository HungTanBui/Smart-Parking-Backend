using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Validation;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;

/// <summary>
/// Validator for CreateVnpayPaymentUrlCommand.
/// </summary>
public class CreateVnpayPaymentUrlValidator : AbstractValidator<CreateVnpayPaymentUrlCommand>
{
    /// <summary>
    /// Initializes validation rules for CreateVnpayPaymentUrlCommand.
    /// </summary>
    /// <param name="returnUrlPolicy">Policy for allowed return/cancel URLs.</param>
    public CreateVnpayPaymentUrlValidator(IReturnUrlPolicy returnUrlPolicy)
    {
        RuleFor(x => x.Amount)
            .MustBeVndAmount(PaymentRuleExtensions.MinGatewayAmount, PaymentMessages.GatewayAmountTooSmall);

        RuleFor(x => x.ReturnUrl)
            .MustBeAllowedReturnUrl(returnUrlPolicy);

        RuleFor(x => x.OrderInfo)
            .NotEmpty()
            .WithMessage(PaymentMessages.OrderInfoRequired)
            .MaximumLength(255)
            .WithMessage(PaymentMessages.OrderInfoMaxLength);
    }
}

