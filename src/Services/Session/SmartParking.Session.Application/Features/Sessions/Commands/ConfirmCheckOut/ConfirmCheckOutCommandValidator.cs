using FluentValidation;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;

/// <summary>
/// Validator for <see cref="ConfirmCheckOutCommand"/> ensuring exit license plate validity.
/// </summary>
public class ConfirmCheckOutCommandValidator : AbstractValidator<ConfirmCheckOutCommand>
{
    public ConfirmCheckOutCommandValidator()
    {
        RuleFor(x => x.ExitLicensePlate)
            .NotEmpty().WithMessage("Biển số xe ra không được để trống.")
            .MaximumLength(20).WithMessage("Biển số xe tối đa 20 ký tự.");
    }
}
