using FluentValidation;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;

/// <summary>
/// Validator for <see cref="ConfirmCheckInCommand"/> ensuring required plate and slot code.
/// </summary>
public class ConfirmCheckInCommandValidator : AbstractValidator<ConfirmCheckInCommand>
{
    public ConfirmCheckInCommandValidator()
    {
        RuleFor(x => x.LicensePlate)
            .NotEmpty().WithMessage("Biển số xe vào không được để trống.")
            .MaximumLength(20).WithMessage("Biển số xe tối đa 20 ký tự.");

        RuleFor(x => x.AssignedSlot)
            .NotEmpty().WithMessage("Ô đỗ chỉ định không được để trống.")
            .MaximumLength(32).WithMessage("Mã ô đỗ tối đa 32 ký tự.");
    }
}
