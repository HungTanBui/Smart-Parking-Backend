using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Common.Validation;
using SmartParking.Vehicle.Application.Helpers;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Domain.ValueObjects;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.SyncVneidVehicles;

/// <summary>
/// Same rules as AddVehicle (valid car plate, one active owner per plate, per-user limit),
/// but reports an outcome per plate instead of failing the whole batch.
/// </summary>
public class SyncVneidVehiclesHandler : IRequestHandler<SyncVneidVehiclesCommand, IReadOnlyList<VneidVehicleSyncResult>>
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly VehicleSettings _settings;
    private readonly ILogger<SyncVneidVehiclesHandler> _logger;

    public SyncVneidVehiclesHandler(IVehicleRepository vehicleRepository, VehicleSettings settings, ILogger<SyncVneidVehiclesHandler> logger)
    {
        _vehicleRepository = vehicleRepository;
        _settings = settings;
        _logger = logger;
    }

    public async Task<IReadOnlyList<VneidVehicleSyncResult>> Handle(SyncVneidVehiclesCommand request, CancellationToken cancellationToken)
    {
        var results = new List<VneidVehicleSyncResult>();
        var seen = new Dictionary<string, VneidVehicleSyncOutcome>(StringComparer.Ordinal);
        int? activeCount = null;

        foreach (var input in request.Vehicles)
        {
            if (!LicensePlate.TryCreate(input.LicensePlate, out var plate)
                || !VehicleTypeParser.TryParseSupported(input.VehicleType, out var vehicleType))
            {
                results.Add(new(input.LicensePlate, VneidVehicleSyncOutcome.Unsupported));
                continue;
            }

            // The same plate twice in one batch counts once and reports what the first one got
            if (seen.TryGetValue(plate!.Value, out var earlier))
            {
                results.Add(new(plate.Display, earlier == VneidVehicleSyncOutcome.Added ? VneidVehicleSyncOutcome.AlreadyYours : earlier));
                continue;
            }

            var outcome = await SyncOneAsync(request.UserId, input, plate, vehicleType, () => activeCount,
                count => activeCount = count, cancellationToken);
            seen[plate.Value] = outcome;
            results.Add(new(plate.Display, outcome));
        }

        return results;
    }

    private async Task<VneidVehicleSyncOutcome> SyncOneAsync(Guid userId, VneidVehicleInput input, LicensePlate plate,
        Domain.Enums.VehicleType vehicleType, Func<int?> getCount, Action<int> setCount, CancellationToken cancellationToken)
    {
        var existing = await _vehicleRepository.GetByNormalizedLicensePlateAsync(plate.Value, cancellationToken);
        if (existing != null) return Classify(existing.UserId, userId, plate.Display);

        var activeCount = getCount() ?? await _vehicleRepository.CountActiveVehiclesByUserIdAsync(userId, cancellationToken);
        setCount(activeCount);
        if (activeCount >= _settings.MaxVehiclesPerUser) return VneidVehicleSyncOutcome.LimitReached;

        var vehicle = Domain.Entities.Vehicle.Create(
            userId: userId,
            licensePlate: plate.Display,
            normalizedLicensePlate: plate.Value,
            vehicleCode: LicensePlateHelper.GenerateVehicleCode(plate.Value),
            engineType: OrNull(input.EngineType),
            vehicleBrand: OrNull(input.Brand),
            vehicleModel: OrNull(input.Model),
            vehicleColor: OrNull(input.Color),
            vehicleType: vehicleType);

        await _vehicleRepository.AddAsync(vehicle, cancellationToken);
        try
        {
            await _vehicleRepository.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicatePlateNumberException)
        {
            // A concurrent registration won the plate (the repository detaches the failed insert)
            var winner = await _vehicleRepository.GetByNormalizedLicensePlateAsync(plate.Value, cancellationToken);
            return winner == null ? VneidVehicleSyncOutcome.OwnedByAnother : Classify(winner.UserId, userId, plate.Display);
        }

        setCount(activeCount + 1);
        return VneidVehicleSyncOutcome.Added;
    }

    // gRPC sends "" for missing fields; store null like AddVehicle does
    private static string? OrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private VneidVehicleSyncOutcome Classify(Guid ownerUserId, Guid userId, string plate)
    {
        if (ownerUserId == userId) return VneidVehicleSyncOutcome.AlreadyYours;

        // The owner's identity stays inside this service; the Owner chose skip-and-log over transferring the vehicle
        _logger.LogWarning("VNeID vehicle sync skipped plate {Plate} for user {UserId}: registered by another account.", plate, userId);
        return VneidVehicleSyncOutcome.OwnedByAnother;
    }
}
