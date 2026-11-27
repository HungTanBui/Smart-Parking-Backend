using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;

/// <summary>
/// Validates <see cref="ForgotWalletPinCommand"/> parameters before dispatching the OTP.
/// </summary>
public class ForgotWalletPinCommandValidator : AbstractValidator<ForgotWalletPinCommand>
{
    /// <summary>
    /// Initializes validation rules for forgot wallet PIN requests.
    /// </summary>
    public ForgotWalletPinCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.Channel)
            .NotEmpty().WithMessage(PaymentMessages.OtpChannelNotSupported)
            .Must(c => c.Equals("Email", StringComparison.OrdinalIgnoreCase) || c.Equals("Sms", StringComparison.OrdinalIgnoreCase))
            .WithMessage(PaymentMessages.OtpChannelNotSupported)
            .WithErrorCode(ErrorCodes.CODE_OTP_CHANNEL_NOT_SUPPORTED);
    }
}

