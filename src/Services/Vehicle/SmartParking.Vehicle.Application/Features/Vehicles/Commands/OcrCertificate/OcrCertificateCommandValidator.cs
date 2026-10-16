using FluentValidation;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.OcrCertificate;

public class OcrCertificateCommandValidator : AbstractValidator<OcrCertificateCommand>
{
    private const int MaxFileSizeInBytes = 10 * 1024 * 1024; // 10 MB

    public OcrCertificateCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage("User ID is required.");

        RuleFor(x => x.FileBytes)
            .NotEmpty()
            .WithMessage("Tệp ảnh giấy đăng ký xe (cà-vẹt) không được để trống.")
            .Must(x => x.Length <= MaxFileSizeInBytes)
            .WithMessage("Kích thước tệp ảnh không được vượt quá 10 MB.");
    }
}
