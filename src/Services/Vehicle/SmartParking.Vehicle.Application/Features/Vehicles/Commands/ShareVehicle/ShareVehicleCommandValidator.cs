using FluentValidation;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.ShareVehicle;

/// <summary>
/// Validator for <see cref="ShareVehicleCommand"/>.
/// </summary>
public class ShareVehicleCommandValidator : AbstractValidator<ShareVehicleCommand>
{
    /// <summary>
    /// Initializes validation rules for vehicle sharing.
    /// </summary>
    public ShareVehicleCommandValidator()
    {
        RuleFor(x => x.VehicleId)
            .NotEmpty()
            .WithMessage("Mã xe không hợp lệ.");

        RuleFor(x => x.OwnerUserId)
            .NotEmpty()
            .WithMessage("Thông tin người dùng không hợp lệ.");

        RuleFor(x => x.RecipientEmail)
            .NotEmpty()
            .WithMessage("Email người nhận không được để trống.")
            .EmailAddress()
            .WithMessage("Email người nhận không đúng định dạng.")
            .MaximumLength(256)
            .WithMessage("Email không được vượt quá 256 ký tự.");

        RuleFor(x => x.RecipientName)
            .MaximumLength(100)
            .WithMessage("Tên người nhận không được vượt quá 100 ký tự.");
    }
}

