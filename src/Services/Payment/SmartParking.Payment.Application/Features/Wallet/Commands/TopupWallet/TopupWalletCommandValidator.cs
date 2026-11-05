using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;

public class TopupWalletCommandValidator : AbstractValidator<TopupWalletCommand>
{
    public TopupWalletCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.Amount)
            .GreaterThanOrEqualTo(10000m)
            .WithMessage(PaymentMessages.InvalidTopupAmount);

        RuleFor(x => x.PaymentMethod)
            .NotEmpty()
            .Must(m => m.Equals("Direct", StringComparison.OrdinalIgnoreCase) ||
                       m.Equals("Vnpay", StringComparison.OrdinalIgnoreCase) ||
                       m.Equals("Payos", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Phương thức nạp tiền không hợp lệ (hỗ trợ: Direct, Vnpay, Payos).");
    }
}

