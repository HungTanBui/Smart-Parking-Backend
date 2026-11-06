using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ChangeWalletPin;

public class ChangeWalletPinCommandValidator : AbstractValidator<ChangeWalletPinCommand>
{
    public ChangeWalletPinCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("UserId không được để trống.");

        RuleFor(x => x.OldPin)
            .NotEmpty().WithMessage("Mã PIN cũ không được để trống.")
            .Matches(@"^\d{6}$").WithMessage(PaymentMessages.InvalidPinFormat);

        RuleFor(x => x.NewPin)
            .NotEmpty().WithMessage("Mã PIN mới không được để trống.")
            .Matches(@"^\d{6}$").WithMessage(PaymentMessages.InvalidPinFormat)
            .NotEqual(x => x.OldPin).WithMessage(PaymentMessages.NewPinMustBeDifferent);

        RuleFor(x => x.ConfirmNewPin)
            .NotEmpty().WithMessage("Vui lòng xác nhận lại mã PIN mới.")
            .Equal(x => x.NewPin).WithMessage(PaymentMessages.PinConfirmationMismatch);
    }
}

