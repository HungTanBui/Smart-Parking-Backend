using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.UpdateWalletSettings;

/// <summary>
/// Validates <see cref="UpdateWalletSettingsCommand"/> threshold and spending limit settings.
/// </summary>
public class UpdateWalletSettingsCommandValidator : AbstractValidator<UpdateWalletSettingsCommand>
{
    /// <summary>
    /// Initializes validation rules for wallet spending and alert settings.
    /// </summary>
    public UpdateWalletSettingsCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.LowBalanceAlertThreshold)
            .GreaterThanOrEqualTo(0)
            .WithMessage(PaymentMessages.InvalidSettingsLimit)
            .WithErrorCode(ErrorCodes.CODE_INVALID_SETTINGS_LIMIT);

        RuleFor(x => x.PinFreePaymentLimit)
            .GreaterThanOrEqualTo(0)
            .WithMessage(PaymentMessages.InvalidSettingsLimit)
            .WithErrorCode(ErrorCodes.CODE_INVALID_SETTINGS_LIMIT);

        RuleFor(x => x.DailySpendingLimit)
            .GreaterThanOrEqualTo(0)
            .WithMessage(PaymentMessages.InvalidSettingsLimit)
            .WithErrorCode(ErrorCodes.CODE_INVALID_SETTINGS_LIMIT);
    }
}

