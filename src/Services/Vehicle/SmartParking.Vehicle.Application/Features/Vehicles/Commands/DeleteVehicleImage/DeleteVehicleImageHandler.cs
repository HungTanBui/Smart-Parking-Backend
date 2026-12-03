using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.DeleteVehicleImage;

public class DeleteVehicleImageHandler : IRequestHandler<DeleteVehicleImageCommand, VehicleDto>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleImageStorage _imageStorage;

    public DeleteVehicleImageHandler(
        IVehicleRepository vehicleRepository,
        VehicleAccess vehicleAccess,
        IVehicleImageStorage imageStorage)
    {
        _vehicleRepository = vehicleRepository;
        _vehicleAccess = vehicleAccess;
        _imageStorage = imageStorage;
    }

    public async Task<VehicleDto> Handle(DeleteVehicleImageCommand request, CancellationToken cancellationToken)
    {
        if (!_imageStorage.IsConfigured)
        {
            throw new ServiceUnavailableException(VehicleMessages.ImageStorageNotConfigured);
        }

        var vehicle = await _vehicleAccess.GetManageableAsync(request.VehicleId, request.UserId, cancellationToken);

        var imagePath = vehicle.ImageObjectPath
            ?? throw new NotFoundException(ErrorCodes.MSG_IMAGE_NOT_FOUND);

        vehicle.RemoveImage();
        _vehicleRepository.Update(vehicle);
        await _vehicleRepository.SaveChangesAsync(cancellationToken);

        await _imageStorage.DeleteAsync(imagePath, cancellationToken);

        return VehicleDto.From(vehicle, request.UserId);
    }
}
