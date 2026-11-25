using FluentValidation;
using SmartParking.Session.Application.Common.Constants;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;

/// <summary>
/// Validator for <see cref="ConfirmCheckOutCommand"/> ensuring exit license plate validity and a sane fee override.
/// </summary>
public class ConfirmCheckOutCommandValidator : AbstractValidator<ConfirmCheckOutCommand>
{
    /// <summary>
    /// Declares the rules: exit plate required, fee override not negative, override reason at most 200 characters, exit code at most 32 and lost-ticket reason at most 200.
    /// </summary>
    public ConfirmCheckOutCommandValidator()
    {
        RuleFor(x => x.ExitLicensePlate)
            .NotEmpty().WithMessage("Biển số xe ra không được để trống.")
            .MaximumLength(20).WithMessage("Biển số xe tối đa 20 ký tự.");

        RuleFor(x => x.TotalFeeVnd)
            .GreaterThanOrEqualTo(0).WithMessage(SessionMessages.FeeOverrideNegative)
            .When(x => x.TotalFeeVnd.HasValue);

        RuleFor(x => x.FeeOverrideReason)
            .MaximumLength(200).WithMessage(SessionMessages.FeeOverrideReasonTooLong)
            .When(x => x.FeeOverrideReason != null);

        RuleFor(x => x.ExitTicketCode)
            .MaximumLength(ExitTicketCheck.MaxCodeLength).WithMessage(SessionMessages.ExitCodeTooLong)
            .When(x => x.ExitTicketCode != null);

        RuleFor(x => x.LostTicketReason)
            .MaximumLength(ExitTicketCheck.MaxLostTicketReasonLength).WithMessage(SessionMessages.LostTicketReasonTooLong)
            .When(x => x.LostTicketReason != null);
    }
}
