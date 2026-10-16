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
    public UploadVehicleImageCommandValidator()
    {
        RuleFor(x => x.Content)
            .Must(content => content is { Length: > 0 and <= VehicleSettings.MaxImageBytes }
                             && ImageFormatDetector.Detect(content) != ImageFormat.Unknown)
            .WithMessage(VehicleMessages.ImageInvalid)
            .OverridePropertyName("file");
    }
}
