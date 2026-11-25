using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Domain.Interfaces;
using VehicleEntity = SmartParking.Vehicle.Domain.Entities.Vehicle;

namespace SmartParking.Vehicle.Application.Common.Access;

/// <summary>
/// Vehicle access roles defining permissions over a vehicle.
/// </summary>
public static class VehicleAccessRoles
{
    /// <summary>
    /// The owner has full rights to manage, edit, delete, and share the vehicle.
    /// </summary>
    public const string Owner = "Owner";

    /// <summary>
    /// A shared user has Entry-Only gate access (camera/LPR recognition & barrier opening) without wallet sharing.
    /// </summary>
    public const string Shared = "Shared";
}

/// <summary>
/// Single place for vehicle permission rules. Handlers must not compare UserId themselves.
/// - CanView: see / use a vehicle (owner or active shared user).
/// - CanManage: edit, delete, change image, manage shares (always owner only).
/// A vehicle the user may not access is reported as "not found" (404) so that the
/// existence of other users' vehicles is never revealed.
/// </summary>
public class VehicleAccess
{
    private readonly IVehicleRepository _vehicleRepository;
    private readonly IVehicleShareRepository? _shareRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="VehicleAccess"/>.
    /// </summary>
    /// <param name="vehicleRepository">The vehicle repository.</param>
    /// <param name="shareRepository">Optional vehicle share repository.</param>
    public VehicleAccess(IVehicleRepository vehicleRepository, IVehicleShareRepository? shareRepository = null)
    {
        _vehicleRepository = vehicleRepository;
        _shareRepository = shareRepository;
    }

    /// <summary>
    /// Synchronous ownership check preserved for backward compatibility.
    /// </summary>
    public static bool CanView(VehicleEntity vehicle, Guid userId) => vehicle.IsActive && vehicle.UserId == userId;

    /// <summary>
    /// Checks whether the user can manage the vehicle (strictly owner).
    /// </summary>
    public static bool CanManage(VehicleEntity vehicle, Guid userId) => vehicle.IsActive && vehicle.UserId == userId;

    /// <summary>
    /// Gets the access role label for the user regarding this vehicle.
    /// </summary>
    public static string GetAccessRole(VehicleEntity vehicle, Guid userId) =>
        vehicle.UserId == userId ? VehicleAccessRoles.Owner : VehicleAccessRoles.Shared;

    /// <summary>
    /// Active vehicles the user can view (owned + actively shared), newest first.
    /// </summary>
    public async Task<IReadOnlyList<VehicleEntity>> GetViewableAsync(Guid userId, CancellationToken cancellationToken)
    {
        var owned = await _vehicleRepository.GetActiveVehiclesByUserIdAsync(userId, cancellationToken);
        if (_shareRepository == null)
        {
            return owned;
        }

        var activeShares = await _shareRepository.GetActiveSharesByUserIdAsync(userId, cancellationToken);
        var sharedVehicles = activeShares
            .Select(s => s.Vehicle)
            .Where(v => v != null && v.IsActive)
            .Cast<VehicleEntity>();

        return owned
            .Concat(sharedVehicles)
            .DistinctBy(v => v.Id)
            .OrderByDescending(v => v.CreatedAt)
            .ToList();
    }

    /// <summary>
    /// Retrieves a vehicle if the user has permission to view it (owner or active recipient).
    /// Throws <see cref="NotFoundException"/> otherwise.
    /// </summary>
    public async Task<VehicleEntity> GetViewableAsync(Guid vehicleId, Guid userId, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleRepository.GetByIdAsync(vehicleId, cancellationToken);
        if (vehicle == null || !vehicle.IsActive)
        {
            throw new NotFoundException(VehicleMessages.VehicleNotFound);
        }

        var canView = vehicle.UserId == userId || (_shareRepository != null && await _shareRepository.HasActiveShareAsync(vehicle.Id, userId, cancellationToken));
        if (!canView)
        {
            throw new NotFoundException(VehicleMessages.VehicleNotFound);
        }

        return vehicle;
    }

    /// <summary>
    /// Retrieves a vehicle if the user is the owner and can manage it.
    /// Throws <see cref="ForbiddenException"/> if the user is an active shared recipient (preventing management actions),
    /// or <see cref="NotFoundException"/> otherwise.
    /// </summary>
    public async Task<VehicleEntity> GetManageableAsync(Guid vehicleId, Guid userId, CancellationToken cancellationToken)
    {
        var vehicle = await _vehicleRepository.GetByIdAsync(vehicleId, cancellationToken);
        if (vehicle == null)
        {
            throw new NotFoundException(VehicleMessages.VehicleNotFound);
        }

        if (vehicle.UserId != userId)
        {
            if (_shareRepository != null && await _shareRepository.HasActiveShareAsync(vehicle.Id, userId, cancellationToken))
            {
                throw new ForbiddenException(VehicleMessages.SharedUserCannotManageVehicle);
            }

            throw new NotFoundException(VehicleMessages.VehicleNotFound);
        }

        if (!vehicle.IsActive)
        {
            throw new NotFoundException(VehicleMessages.VehicleNotFound);
        }

        return vehicle;
    }
}
