using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Validation;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;

public class TransferWalletCommandValidator : AbstractValidator<TransferWalletCommand>
{
    public TransferWalletCommandValidator()
    {
        RuleFor(x => x.SenderUserId)
            .NotEmpty().WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x)
            .Must(x => (x.ReceiverUserId.HasValue && x.ReceiverUserId.Value != Guid.Empty) || !string.IsNullOrWhiteSpace(x.ReceiverPhone))
            .WithMessage(PaymentMessages.ReceiverPhoneOrIdRequired);

        When(x => x.ReceiverUserId.HasValue && x.ReceiverUserId.Value != Guid.Empty, () =>
        {
            RuleFor(x => x.ReceiverUserId)
                .NotEqual(x => x.SenderUserId).WithMessage(PaymentMessages.CannotTransferToSelf);
        });

        RuleFor(x => x.Amount)
            .MustBeVndAmount(10000m, PaymentMessages.InvalidTransferAmount);

        RuleFor(x => x.Pin)
            .NotEmpty().WithMessage("Mã PIN ví không được để trống.")
            .Matches(@"^\d{6}$").WithMessage(PaymentMessages.InvalidPinFormat);
    }
}
