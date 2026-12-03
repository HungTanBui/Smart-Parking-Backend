using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Validation;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;

public class TopupWalletCommandValidator : AbstractValidator<TopupWalletCommand>
{
    /// <summary>
    /// Initializes validation rules for TopupWalletCommand.
    /// </summary>
    /// <param name="returnUrlPolicy">Policy for allowed return/cancel URLs.</param>
    public TopupWalletCommandValidator(IReturnUrlPolicy returnUrlPolicy)
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.Amount)
            .MustBeVndAmount(10000m, PaymentMessages.InvalidTopupAmount);

        RuleFor(x => x)
            .Must(x => TopupWalletCommandHandler.IsMethodAllowed(x.PaymentMethod, x.IsAdmin))
            .OverridePropertyName(nameof(TopupWalletCommand.PaymentMethod))
            .WithMessage(PaymentMessages.TopupMethodNotAllowed);

        RuleFor(x => x.ReturnUrl)
            .MustBeAllowedReturnUrl(returnUrlPolicy);

        RuleFor(x => x.CancelUrl)
            .MustBeAllowedReturnUrl(returnUrlPolicy);
    }
}

