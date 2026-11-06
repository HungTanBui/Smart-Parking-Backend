using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;

public class ResetWalletPinCommandValidator : AbstractValidator<ResetWalletPinCommand>
{
    public ResetWalletPinCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("UserId không được để trống.");

        RuleFor(x => x.Otp)
            .NotEmpty().WithMessage("Mã OTP không được để trống.")
            .Matches(@"^\d{6}$").WithMessage(PaymentMessages.InvalidOtpFormat);

        RuleFor(x => x.NewPin)
            .NotEmpty().WithMessage("Mã PIN mới không được để trống.")
            .Matches(@"^\d{6}$").WithMessage(PaymentMessages.InvalidPinFormat);

        RuleFor(x => x.ConfirmNewPin)
            .NotEmpty().WithMessage("Xác nhận mã PIN mới không được để trống.")
            .Equal(x => x.NewPin).WithMessage(PaymentMessages.PinConfirmationMismatch);
    }
}

