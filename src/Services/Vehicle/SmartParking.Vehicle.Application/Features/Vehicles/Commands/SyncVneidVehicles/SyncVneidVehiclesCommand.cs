using MediatR;

namespace SmartParking.Vehicle.Application.Features.Vehicles.Commands.SyncVneidVehicles;

public record VneidVehicleInput(
    string LicensePlate,
    string? VehicleType,
    string? EngineType,
    string? Brand,
    string? Model,
    string? Color);

public enum VneidVehicleSyncOutcome
{
    Added,
    AlreadyYours,
    OwnedByAnother,
    Unsupported,
    LimitReached
}

public record VneidVehicleSyncResult(string LicensePlate, VneidVehicleSyncOutcome Outcome);

/// <summary>
/// Adds the citizen's own vehicles reported by VNeID to the user's account (only adds, never removes or transfers).
/// </summary>
public record SyncVneidVehiclesCommand(Guid UserId, IReadOnlyList<VneidVehicleInput> Vehicles)
    : IRequest<IReadOnlyList<VneidVehicleSyncResult>>;
