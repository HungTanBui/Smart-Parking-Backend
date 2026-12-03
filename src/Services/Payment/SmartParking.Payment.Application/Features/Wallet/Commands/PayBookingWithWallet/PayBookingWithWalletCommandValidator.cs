using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;

public class PayBookingWithWalletCommandValidator : AbstractValidator<PayBookingWithWalletCommand>
{
    public PayBookingWithWalletCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.BookingId)
            .NotEmpty()
            .WithMessage("Mã đặt chỗ không được để trống.");
    }
}

