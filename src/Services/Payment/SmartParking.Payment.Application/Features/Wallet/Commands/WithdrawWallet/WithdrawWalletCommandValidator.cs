using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;

public class WithdrawWalletCommandValidator : AbstractValidator<WithdrawWalletCommand>
{
    public WithdrawWalletCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.Amount)
            .GreaterThanOrEqualTo(50000m)
            .WithMessage(PaymentMessages.InvalidWithdrawAmount);

        RuleFor(x => x.BankName)
            .NotEmpty()
            .WithMessage("Tên ngân hàng thụ hưởng không được để trống.")
            .MaximumLength(100)
            .WithMessage("Tên ngân hàng tối đa 100 ký tự.");

        RuleFor(x => x.BankAccountNumber)
            .NotEmpty()
            .WithMessage("Số tài khoản ngân hàng không được để trống.")
            .MaximumLength(50)
            .WithMessage("Số tài khoản tối đa 50 ký tự.");

        RuleFor(x => x.BankAccountHolder)
            .NotEmpty()
            .WithMessage("Tên chủ tài khoản không được để trống.")
            .MaximumLength(150)
            .WithMessage("Tên chủ tài khoản tối đa 150 ký tự.");

        RuleFor(x => x.Pin)
            .NotEmpty()
            .WithMessage("Mã PIN ví không được để trống.")
            .Matches(@"^\d{6}$")
            .WithMessage(PaymentMessages.InvalidPinFormat);
    }
}
