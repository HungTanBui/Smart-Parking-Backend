using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Validation;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Helpers;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Domain.ValueObjects;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;

public class EditVehicleHandler : IRequestHandler<EditVehicleCommand, VehicleDto>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly VehicleAccess _vehicleAccess;

    public EditVehicleHandler(IVehicleRepository vehicleRepository, VehicleAccess vehicleAccess)
    {
        _vehicleRepository = vehicleRepository;
        _vehicleAccess = vehicleAccess;
    }

    public async Task<VehicleDto> Handle(EditVehicleCommand request, CancellationToken cancellationToken)
    {
        // Not found or not the owner -> 404 (never reveal other users' vehicles)
        var vehicle = await _vehicleAccess.GetManageableAsync(request.VehicleId, request.UserId, cancellationToken);

        if (!LicensePlate.TryCreate(request.LicensePlate, out var plate))
        {
            throw new BusinessRuleException(VehicleMessages.PlateInvalid);
        }

        if (!VehicleTypeParser.TryParseSupported(request.VehicleType, out var vehicleType))
        {
            throw new BusinessRuleException(VehicleMessages.VehicleTypeUnsupported);
        }

        // Keeping its own plate is fine; taking the plate of another active vehicle is not
        await PlateUniqueness.EnsureAvailableAsync(_vehicleRepository, plate!.Value, request.UserId, vehicle.Id, cancellationToken);

        vehicle.UpdateDetails(
            licensePlate: plate.Display,
            normalizedLicensePlate: plate.Value,
            vehicleCode: LicensePlateHelper.GenerateVehicleCode(plate.Value),
            vehicleType: vehicleType,
            engineType: request.EngineType,
            vehicleBrand: request.VehicleBrand,
            vehicleModel: request.VehicleModel,
            customName: request.CustomName,
            vehicleColor: request.VehicleColor,
            autoPayment: request.AutoPayment);

        _vehicleRepository.Update(vehicle);
        try
        {
            await _vehicleRepository.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicatePlateNumberException)
        {
            throw await PlateUniqueness.ConflictAfterRaceAsync(_vehicleRepository, plate.Value, request.UserId, cancellationToken);
        }

        return VehicleDto.From(vehicle, request.UserId);
    }
}
