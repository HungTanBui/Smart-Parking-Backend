using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Validation;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreateDebtPaymentUrl;

/// <summary>
/// Validator for CreateDebtPaymentUrlCommand.
/// Enforces business constraints using centralized PaymentMessages.
/// </summary>
public class CreateDebtPaymentUrlCommandValidator : AbstractValidator<CreateDebtPaymentUrlCommand>
{
    /// <summary>
    /// Initializes validation rules for CreateDebtPaymentUrlCommand.
    /// </summary>
    /// <param name="returnUrlPolicy">Policy for allowed return/cancel URLs.</param>
    public CreateDebtPaymentUrlCommandValidator(IReturnUrlPolicy returnUrlPolicy)
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.SessionId)
            .NotEmpty()
            .WithMessage(PaymentMessages.SessionIdRequired)
            .WithErrorCode(ErrorCodes.CODE_SESSION_ID_REQUIRED);

        RuleFor(x => x.LicensePlate)
            .NotEmpty()
            .WithMessage(PaymentMessages.LicensePlateRequired)
            .WithErrorCode(ErrorCodes.CODE_LICENSE_PLATE_REQUIRED);

        RuleFor(x => x.Amount)
            .MustBeVndAmount(PaymentRuleExtensions.MinGatewayAmount, PaymentMessages.GatewayAmountTooSmall);

        RuleFor(x => x.ReturnUrl)
            .MustBeAllowedReturnUrl(returnUrlPolicy);

        RuleFor(x => x.CancelUrl)
            .MustBeAllowedReturnUrl(returnUrlPolicy);

        RuleFor(x => x.PaymentMethod)
            .Must(m => m == PaymentMethod.PayOs || m == PaymentMethod.Vnpay)
            .WithMessage(PaymentMessages.DebtPaymentMethodInvalid)
            .WithErrorCode(ErrorCodes.CODE_DEBT_PAYMENT_METHOD_INVALID);
    }
}
