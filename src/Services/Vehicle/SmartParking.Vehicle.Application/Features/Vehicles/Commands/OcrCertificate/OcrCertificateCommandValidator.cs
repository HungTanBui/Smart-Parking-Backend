using FluentValidation;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Images;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.OcrCertificate;

public class OcrCertificateCommandValidator : AbstractValidator<OcrCertificateCommand>
{
    public const int MaxFileSizeInBytes = 5 * 1024 * 1024; // 5 MB

    /// <summary>
    /// Initializes a new instance of the <see cref="OcrCertificateCommandValidator"/> class and configures validation rules for vehicle certificate OCR uploads.
    /// </summary>
    public OcrCertificateCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty()
            .WithMessage(VehicleMessages.Unauthenticated);

        // Real JPG/PNG content (magic bytes), not the file name or Content-Type
        RuleFor(x => x.FileBytes)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(ErrorCodes.MSG_CERTIFICATE_REQUIRED)
            .Must(bytes => bytes.Length <= MaxFileSizeInBytes && ImageFormatDetector.Detect(bytes) != ImageFormat.Unknown)
            .WithMessage(ErrorCodes.MSG_CERTIFICATE_INVALID)
            .OverridePropertyName("file");
    }
}
