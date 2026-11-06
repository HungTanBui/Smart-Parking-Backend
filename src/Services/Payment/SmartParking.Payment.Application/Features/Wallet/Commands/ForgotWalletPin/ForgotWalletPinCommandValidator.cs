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

        When(x => !string.IsNullOrWhiteSpace(x.Destination) && x.Channel.Equals("Email", StringComparison.OrdinalIgnoreCase), () =>
        {
            RuleFor(x => x.Destination)
                .EmailAddress().WithMessage("Địa chỉ email không đúng định dạng.");
        });

        When(x => !string.IsNullOrWhiteSpace(x.Destination) && x.Channel.Equals("Sms", StringComparison.OrdinalIgnoreCase), () =>
        {
            RuleFor(x => x.Destination)
                .Matches(@"^(0|\+84)[0-9]{9,10}$").WithMessage("Số điện thoại không đúng định dạng.");
        });
    }
}

