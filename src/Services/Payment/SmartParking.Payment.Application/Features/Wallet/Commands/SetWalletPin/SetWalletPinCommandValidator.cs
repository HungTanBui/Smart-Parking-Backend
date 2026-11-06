using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.SetWalletPin;

public class SetWalletPinCommandValidator : AbstractValidator<SetWalletPinCommand>
{
    public SetWalletPinCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("UserId không được để trống.");

        RuleFor(x => x.Pin)
            .NotEmpty().WithMessage("Mã PIN không được để trống.")
            .Matches(@"^\d{6}$").WithMessage(PaymentMessages.InvalidPinFormat);

        RuleFor(x => x.ConfirmPin)
            .NotEmpty().WithMessage("Vui lòng xác nhận lại mã PIN.")
            .Equal(x => x.Pin).WithMessage(PaymentMessages.PinConfirmationMismatch);
    }
}

