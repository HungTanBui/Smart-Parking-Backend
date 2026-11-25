using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;

public class ForgotWalletPinCommandValidator : AbstractValidator<ForgotWalletPinCommand>
{
    public ForgotWalletPinCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("UserId không được để trống.");

        RuleFor(x => x.Channel)
            .NotEmpty().WithMessage("Kênh gửi OTP không được để trống.")
            .Must(c => c.Equals("Email", StringComparison.OrdinalIgnoreCase) || c.Equals("Sms", StringComparison.OrdinalIgnoreCase))
            .WithMessage(PaymentMessages.OtpChannelNotSupported);
    }
}

