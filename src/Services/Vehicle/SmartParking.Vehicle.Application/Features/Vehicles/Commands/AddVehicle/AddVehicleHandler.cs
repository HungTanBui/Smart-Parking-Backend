using MediatR;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Helpers;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;

public class AddVehicleHandler : IRequestHandler<AddVehicleCommand, VehicleDto>
{
    private readonly IVehicleRepository _vehicleRepository;

    public AddVehicleHandler(IVehicleRepository vehicleRepository)
    {
        _vehicleRepository = vehicleRepository;
    }

    public async Task<VehicleDto> Handle(AddVehicleCommand request, CancellationToken cancellationToken)
    {
        if (!LicensePlateHelper.IsValid(request.LicensePlate))
        {
            throw new InvalidOperationException("Biển số xe không đúng định dạng quy định hoặc đã tồn tại.");
        }

        var normalizedPlate = LicensePlateHelper.Normalize(request.LicensePlate);
        var formattedPlate = LicensePlateHelper.Format(request.LicensePlate);

        // Check if an active vehicle with this license plate already exists in the system
        var plateExists = await _vehicleRepository.ExistsActiveLicensePlateAsync(normalizedPlate, null, cancellationToken);
        if (plateExists)
        {
            throw new InvalidOperationException("Biển số xe không đúng định dạng quy định hoặc đã tồn tại.");
        }

        var vehicleCode = LicensePlateHelper.GenerateVehicleCode(request.LicensePlate);

        var vehicle = Domain.Entities.Vehicle.Create(
            userId: request.UserId,
            licensePlate: formattedPlate,
            normalizedLicensePlate: normalizedPlate,
            vehicleCode: vehicleCode,
            engineType: request.EngineType,
            vehicleBrand: request.VehicleBrand,
            vehicleModel: request.VehicleModel,
            customName: request.CustomName,
            vehicleColor: request.VehicleColor,
            autoPayment: request.AutoPayment
        );

        await _vehicleRepository.AddAsync(vehicle, cancellationToken);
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
