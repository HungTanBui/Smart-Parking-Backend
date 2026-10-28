using FluentValidation;

namespace SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;

/// <summary>
/// Validator for <see cref="RecognizeVehicleCommand"/> validating image bytes, content type and recognition mode.
/// </summary>
public class RecognizeVehicleCommandValidator : AbstractValidator<RecognizeVehicleCommand>
{
    public RecognizeVehicleCommandValidator()
    {
        RuleFor(x => x.ImageBytes)
            .NotEmpty().WithMessage("Dữ liệu hình ảnh nhận diện không được để trống.");

        RuleFor(x => x.ContentType)
            .NotEmpty().WithMessage("Định dạng hình ảnh không được để trống.")
            .Must(ct => ct != null && ct.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Định dạng tệp không hợp lệ, phải là tệp hình ảnh.");

        RuleFor(x => x.Mode)
            .NotEmpty().WithMessage("Chế độ nhận diện không được để trống.")
            .Must(m => m != null && (m.Equals("checkin", StringComparison.OrdinalIgnoreCase) || m.Equals("checkout", StringComparison.OrdinalIgnoreCase)))
            .WithMessage("Chế độ nhận diện chỉ chấp nhận 'checkin' hoặc 'checkout'.");
    }
}
