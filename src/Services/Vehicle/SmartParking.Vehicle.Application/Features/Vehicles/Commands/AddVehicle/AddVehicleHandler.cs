using MediatR;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Common.Validation;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Helpers;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Domain.ValueObjects;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;

public class AddVehicleHandler : IRequestHandler<AddVehicleCommand, VehicleDto>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly VehicleSettings _settings;

    public AddVehicleHandler(IVehicleRepository vehicleRepository, VehicleSettings settings)
    {
        _vehicleRepository = vehicleRepository;
        _settings = settings;
    }

    /// <summary>Registers a vehicle with Auto-pay disabled until the owner authorizes it.</summary>
    /// <param name="request">Vehicle registration request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The registered vehicle.</returns>
    public async Task<VehicleDto> Handle(AddVehicleCommand request, CancellationToken cancellationToken)
    {
        // The validator already checked the format; re-check so the handler is safe on its own
        if (!LicensePlate.TryCreate(request.LicensePlate, out var plate))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PLATE_INVALID);
        }

        if (!VehicleTypeParser.TryParseSupported(request.VehicleType, out var vehicleType))
        {
            throw new BusinessRuleException(VehicleMessages.VehicleTypeUnsupported);
        }

        await PlateUniqueness.EnsureAvailableAsync(_vehicleRepository, plate!.Value, request.UserId, null, cancellationToken);

        // BR-VEH-01: limited number of active vehicles per personal account
        var activeCount = await _vehicleRepository.CountActiveVehiclesByUserIdAsync(request.UserId, cancellationToken);
        if (activeCount >= _settings.MaxVehiclesPerUser)
        {
            throw new BusinessRuleException(string.Format(ErrorCodes.MSG_MAX_VEHICLES_REACHED, _settings.MaxVehiclesPerUser));
        }

        var vehicle = Domain.Entities.Vehicle.Create(
            userId: request.UserId,
            licensePlate: plate.Display,
            normalizedLicensePlate: plate.Value,
            vehicleCode: LicensePlateHelper.GenerateVehicleCode(plate.Value),
            engineType: request.EngineType,
            vehicleBrand: request.VehicleBrand,
            vehicleModel: request.VehicleModel,
            customName: request.CustomName,
            vehicleColor: request.VehicleColor,
            vehicleType: vehicleType,
            autoPayment: false
        );

        await _vehicleRepository.AddAsync(vehicle, cancellationToken);
        try
        {
            await _vehicleRepository.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicatePlateNumberException)
        {
            // Lost a race with a concurrent registration of the same plate
            throw await PlateUniqueness.ConflictAfterRaceAsync(_vehicleRepository, plate.Value, request.UserId, cancellationToken);
        }

        return VehicleDto.From(vehicle, request.UserId);
    }
}
