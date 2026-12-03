using FluentValidation;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Images;
using SmartParking.Vehicle.Application.Common.Settings;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.UploadVehicleImage;

/// <summary>
/// Checked BEFORE anything is sent to storage: real JPG/PNG content (magic bytes) and at most 5MB.
/// </summary>
public class UploadVehicleImageCommandValidator : AbstractValidator<UploadVehicleImageCommand>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UploadVehicleImageCommandValidator"/> class and configures validation rules for vehicle image uploads.
    /// </summary>
    public UploadVehicleImageCommandValidator()
    {
        RuleFor(x => x.Content)
            .Must(content => content is { Length: > 0 and <= VehicleSettings.MaxImageBytes }
                             && ImageFormatDetector.Detect(content) != ImageFormat.Unknown)
            .WithMessage(ErrorCodes.MSG_IMAGE_INVALID)
            .OverridePropertyName("file");
    }
}
