using MediatR;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Validation;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Helpers;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.ValueObjects;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;

public class EditVehicleHandler : IRequestHandler<EditVehicleCommand, VehicleDto>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly VehicleAccess _vehicleAccess;

    private readonly IVehicleAutoPaymentAuthorization? _autoPaymentAuthorization;

    /// <summary>Creates the vehicle update handler.</summary>
    /// <param name="vehicleRepository">Stores vehicle details.</param>
    /// <param name="vehicleAccess">Verifies ownership.</param>
    /// <param name="autoPaymentAuthorization">Verifies wallet eligibility and consent.</param>
    public EditVehicleHandler(IVehicleRepository vehicleRepository, VehicleAccess vehicleAccess,
        IVehicleAutoPaymentAuthorization? autoPaymentAuthorization = null)
    {
        _vehicleRepository = vehicleRepository;
        _vehicleAccess = vehicleAccess;
        _autoPaymentAuthorization = autoPaymentAuthorization;
    }

    /// <summary>Updates the owner's vehicle and authorizes any new Auto-pay consent.</summary>
    /// <param name="request">Vehicle details and optional consent.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated vehicle.</returns>
    public async Task<VehicleDto> Handle(EditVehicleCommand request, CancellationToken cancellationToken)
    {
        // Not found or not the owner -> 404 (never reveal other users' vehicles)
        var vehicle = await _vehicleAccess.GetManageableAsync(request.VehicleId, request.UserId, cancellationToken);

        if (!LicensePlate.TryCreate(request.LicensePlate, out var plate))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PLATE_INVALID);
        }

        if (!VehicleTypeParser.TryParseSupported(request.VehicleType, out var vehicleType))
        {
            throw new BusinessRuleException(VehicleMessages.VehicleTypeUnsupported);
        }

        // Keeping its own plate is fine; taking the plate of another active vehicle is not
        await PlateUniqueness.EnsureAvailableAsync(_vehicleRepository, plate!.Value, request.UserId, vehicle.Id, cancellationToken);

        var plateChanged = !string.Equals(vehicle.NormalizedLicensePlate, plate.Value, StringComparison.Ordinal);
        var autoPayment = plateChanged ? false : request.AutoPayment;
        if (autoPayment == true && !vehicle.AutoPayment)
        {
            if (string.IsNullOrEmpty(request.AutoPaymentPin) || _autoPaymentAuthorization == null)
                throw new BusinessRuleException("Nhập mã PIN ví SPACEIN để bật Auto-pay.");

            var error = await _autoPaymentAuthorization.AuthorizeAsync(request.UserId, request.AutoPaymentPin, cancellationToken);
            if (error.Length > 0)
                throw new BusinessRuleException(error);
        }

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
            autoPayment: autoPayment);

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
