using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Domain.Interfaces;

/// <summary>
/// Repository interface for managing vehicle access sharing records (BR-VEH-03).
/// </summary>
public interface IVehicleShareRepository
{
    /// <summary>
    /// Gets a vehicle share by its unique identifier.
    /// </summary>
    /// <param name="id">The share ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The vehicle share record, or null if not found.</returns>
    Task<VehicleShare?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Gets all active shares for a given vehicle.
    /// </summary>
    /// <param name="vehicleId">The vehicle ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Read-only list of active shares.</returns>
    Task<IReadOnlyList<VehicleShare>> GetActiveSharesByVehicleIdAsync(Guid vehicleId, CancellationToken ct = default);

    /// <summary>
    /// Gets all active shares granted to a specific user (where user is recipient).
    /// </summary>
    /// <param name="userId">The recipient user ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Read-only list of active shares with included Vehicle.</returns>
    Task<IReadOnlyList<VehicleShare>> GetActiveSharesByUserIdAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Checks whether a user has an active share for the specified vehicle.
    /// </summary>
    /// <param name="vehicleId">The vehicle ID.</param>
    /// <param name="userId">The recipient user ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True if user has an active share, false otherwise.</returns>
    Task<bool> HasActiveShareAsync(Guid vehicleId, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Gets an active share for a vehicle and recipient email, if one already exists.
    /// </summary>
    /// <param name="vehicleId">The vehicle ID.</param>
    /// <param name="recipientEmail">The normalized recipient email.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The active vehicle share, or null if none exists.</returns>
    Task<VehicleShare?> GetActiveShareByVehicleAndEmailAsync(Guid vehicleId, string recipientEmail, CancellationToken ct = default);

    /// <summary>
    /// Counts the number of active shares for a vehicle.
    /// </summary>
    /// <param name="vehicleId">The vehicle ID.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Count of active shares.</returns>
    Task<int> CountActiveSharesByVehicleIdAsync(Guid vehicleId, CancellationToken ct = default);

    /// <summary>
    /// Adds a new vehicle share entity to the repository.
    /// </summary>
    /// <param name="share">The vehicle share entity.</param>
    /// <param name="ct">Cancellation token.</param>
    Task AddAsync(VehicleShare share, CancellationToken ct = default);

    /// <summary>
    /// Marks a vehicle share entity as modified.
    /// </summary>
    /// <param name="share">The vehicle share entity.</param>
    void Update(VehicleShare share);

    /// <summary>
    /// Persists changes to the data store.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Number of state entries written.</returns>
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

