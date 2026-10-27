using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Images;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.UploadVehicleImage;

public class UploadVehicleImageHandler : IRequestHandler<UploadVehicleImageCommand, VehicleDto>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleImageStorage _imageStorage;

    public UploadVehicleImageHandler(
        IVehicleRepository vehicleRepository,
        VehicleAccess vehicleAccess,
        IVehicleImageStorage imageStorage)
    {
        _vehicleRepository = vehicleRepository;
        _vehicleAccess = vehicleAccess;
        _imageStorage = imageStorage;
    }

    public async Task<VehicleDto> Handle(UploadVehicleImageCommand request, CancellationToken cancellationToken)
    {
        if (!_imageStorage.IsConfigured)
        {
            throw new ServiceUnavailableException(VehicleMessages.ImageStorageNotConfigured);
        }

        var vehicle = await _vehicleAccess.GetManageableAsync(request.VehicleId, request.UserId, cancellationToken);

        var format = ImageFormatDetector.Detect(request.Content);
        var newPath = await _imageStorage.UploadAsync(vehicle.Id, request.Content, format, cancellationToken);
        var oldPath = vehicle.ImageObjectPath;

        vehicle.SetImage(newPath);
        _vehicleRepository.Update(vehicle);
        try
        {
            await _vehicleRepository.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Do not leave an orphan image in storage when the database update fails
            await _imageStorage.DeleteAsync(newPath, CancellationToken.None);
            throw;
        }

        // Replacing an image removes the previous one (best effort)
        if (oldPath != null)
        {
            await _imageStorage.DeleteAsync(oldPath, cancellationToken);
        }

        return VehicleDto.From(vehicle, request.UserId);
    }
}
