using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.RemoveVehicle;

public class RemoveVehicleHandler : IRequestHandler<RemoveVehicleCommand, bool>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly VehicleAccess _vehicleAccess;
    private readonly IVehicleUsageChecker _usageChecker;
    private readonly IVehicleImageStorage _imageStorage;

    public RemoveVehicleHandler(
        IVehicleRepository vehicleRepository,
        VehicleAccess vehicleAccess,
        IVehicleUsageChecker usageChecker,
        IVehicleImageStorage imageStorage)
    {
        _vehicleRepository = vehicleRepository;
        _vehicleAccess = vehicleAccess;
        _usageChecker = usageChecker;
        _imageStorage = imageStorage;
    }

    public async Task<bool> Handle(RemoveVehicleCommand request, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleAccess.GetManageableAsync(request.VehicleId, request.UserId, cancellationToken);

        // OR-USER-08: open session, future booking or valid monthly pass blocks deletion
        if (await _usageChecker.IsInUseAsync(vehicle.Id, cancellationToken))
        {
            throw new ConflictException(ErrorCodes.MSG_VEHICLE_IN_USE, ErrorCodes.VehicleInUse);
        }

        var imagePath = vehicle.ImageObjectPath;

        // Soft delete: the plate can be registered again; the image is removed with the vehicle
        vehicle.RemoveImage();
        vehicle.Deactivate();

        _vehicleRepository.Update(vehicle);
        await _vehicleRepository.SaveChangesAsync(cancellationToken);

        if (imagePath != null && _imageStorage.IsConfigured)
        {
            await _imageStorage.DeleteAsync(imagePath, cancellationToken);
        }

        return true;
    }
}
