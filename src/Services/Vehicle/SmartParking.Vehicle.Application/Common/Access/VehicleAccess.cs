using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Domain.Interfaces;
using VehicleEntity = SmartParking.Vehicle.Domain.Entities.Vehicle;

namespace SmartParking.Vehicle.Application.Common.Access;

public static class VehicleAccessRoles
{
    public const string Owner = "Owner";
    // "Shared" will be added with vehicle sharing (BR-VEH-03).
}

/// <summary>
/// Single place for vehicle permission rules. Handlers must not compare UserId themselves.
/// - CanView: see / use a vehicle (today: owner; later: owner or shared with the user).
/// - CanManage: edit, delete, change image (always owner only).
/// A vehicle the user may not access is reported as "not found" (404) so that the
/// existence of other users' vehicles is never revealed.
/// </summary>
public class VehicleAccess
{
    private readonly IVehicleRepository _vehicleRepository;

    public VehicleAccess(IVehicleRepository vehicleRepository)
    {
        _vehicleRepository = vehicleRepository;
    }

    public static bool CanView(VehicleEntity vehicle, Guid userId) => vehicle.IsActive && vehicle.UserId == userId;

    public static bool CanManage(VehicleEntity vehicle, Guid userId) => vehicle.IsActive && vehicle.UserId == userId;

    public static string GetAccessRole(VehicleEntity vehicle, Guid userId) => VehicleAccessRoles.Owner;

    /// <summary>Active vehicles the user can view, newest first.</summary>
    public Task<IReadOnlyList<VehicleEntity>> GetViewableAsync(Guid userId, CancellationToken cancellationToken) =>
        _vehicleRepository.GetActiveVehiclesByUserIdAsync(userId, cancellationToken);

    public async Task<VehicleEntity> GetViewableAsync(Guid vehicleId, Guid userId, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleRepository.GetByIdAsync(vehicleId, cancellationToken);
        if (vehicle == null || !CanView(vehicle, userId))
        {
            throw new NotFoundException(VehicleMessages.VehicleNotFound);
        }

        return vehicle;
    }

    public async Task<VehicleEntity> GetManageableAsync(Guid vehicleId, Guid userId, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleRepository.GetByIdAsync(vehicleId, cancellationToken);
        if (vehicle == null || !CanManage(vehicle, userId))
        {
            throw new NotFoundException(VehicleMessages.VehicleNotFound);
        }

        return vehicle;
    }
}
