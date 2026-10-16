using MediatR;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;

public class EditVehicleHandler : IRequestHandler<EditVehicleCommand, VehicleDto>
{
    private readonly IVehicleRepository _vehicleRepository;

    public EditVehicleHandler(IVehicleRepository vehicleRepository)
    {
        _vehicleRepository = vehicleRepository;
    }

    public async Task<VehicleDto> Handle(EditVehicleCommand request, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleRepository.GetByIdOrCodeAsync(request.VehicleId, cancellationToken);
        if (vehicle == null || !vehicle.IsActive)
        {
            throw new KeyNotFoundException("Không tìm thấy phương tiện trong hệ thống (Vehicle not found).");
        }

        if (vehicle.UserId != request.UserId)
        {
            throw new UnauthorizedAccessException("Bạn không có quyền chỉnh sửa thông tin phương tiện này.");
        }

        vehicle.UpdateInformation(request.CustomName, request.VehicleColor, request.EngineType);

        _vehicleRepository.Update(vehicle);
        await _vehicleRepository.SaveChangesAsync(cancellationToken);

        return new VehicleDto(
            VehicleId: vehicle.VehicleCode,
            LicensePlate: vehicle.LicensePlate,
            EngineType: vehicle.EngineType,
            VehicleBrand: vehicle.VehicleBrand,
            VehicleModel: vehicle.VehicleModel,
            CustomName: vehicle.CustomName,
            VehicleColor: vehicle.VehicleColor,
            AutoPayment: vehicle.AutoPayment,
            Id: vehicle.Id,
            IsActive: vehicle.IsActive
        );
    }
}
