using MediatR;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.RemoveVehicle;

public class RemoveVehicleHandler : IRequestHandler<RemoveVehicleCommand, bool>
{
    private readonly IVehicleRepository _vehicleRepository;

    public RemoveVehicleHandler(IVehicleRepository vehicleRepository)
    {
        _vehicleRepository = vehicleRepository;
    }

    public async Task<bool> Handle(RemoveVehicleCommand request, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleRepository.GetByIdOrCodeAsync(request.VehicleId, cancellationToken);
        if (vehicle == null || !vehicle.IsActive)
        {
            throw new KeyNotFoundException("Không tìm thấy phương tiện trong hệ thống (Vehicle not found).");
        }

        if (vehicle.UserId != request.UserId)
        {
            throw new UnauthorizedAccessException("Bạn không có quyền gỡ phương tiện này.");
        }

        vehicle.Deactivate();

        _vehicleRepository.Update(vehicle);
        await _vehicleRepository.SaveChangesAsync(cancellationToken);

        return true;
    }
}
