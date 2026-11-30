using FluentValidation;
using SmartParking.Payment.Application.Common.Constants;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;

/// <summary>
/// Validates <see cref="ResetWalletPinCommand"/> OTP and PIN confirmation fields.
/// </summary>
public class ResetWalletPinCommandValidator : AbstractValidator<ResetWalletPinCommand>
{
    /// <summary>
    /// Initializes validation rules for resetting a wallet PIN with OTP.
    /// </summary>
    public ResetWalletPinCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage(PaymentMessages.UnauthorizedAccess);

        RuleFor(x => x.Otp)
            .NotEmpty().WithMessage("Mã OTP không được để trống.")
            .Matches(@"^\d{6}$")
            .WithMessage(PaymentMessages.InvalidOtpFormat)
            .WithErrorCode(ErrorCodes.CODE_INVALID_OTP_FORMAT);

        RuleFor(x => x.NewPin)
            .NotEmpty().WithMessage("Mã PIN mới không được để trống.")
            .Matches(@"^\d{6}$")
            .WithMessage(PaymentMessages.InvalidPinFormat)
            .WithErrorCode(ErrorCodes.CODE_INVALID_WALLET_PIN);

        RuleFor(x => x.ConfirmNewPin)
            .NotEmpty().WithMessage("Xác nhận mã PIN mới không được để trống.")
            .Equal(x => x.NewPin).WithMessage(PaymentMessages.PinConfirmationMismatch);
    }
}

