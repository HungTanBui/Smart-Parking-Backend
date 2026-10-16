using FluentValidation;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Images;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.OcrCertificate;

public class OcrCertificateCommandValidator : AbstractValidator<OcrCertificateCommand>
{
    public const int MaxFileSizeInBytes = 10 * 1024 * 1024; // 10 MB

    public OcrCertificateCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(VehicleMessages.Unauthenticated);

        // Real JPG/PNG content (magic bytes), not the file name or Content-Type
        RuleFor(x => x.FileBytes)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(VehicleMessages.CertificateRequired)
            .Must(bytes => bytes.Length <= MaxFileSizeInBytes && ImageFormatDetector.Detect(bytes) != ImageFormat.Unknown)
            .WithMessage(VehicleMessages.CertificateInvalid)
            .OverridePropertyName("file");
    }
}
