namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// Asks Vehicle service whether a plate belongs to a user, so a booking cannot be made for someone else's car (B-04).
/// </summary>
public interface IVehicleOwnershipClient
{
    /// <summary>
    /// True when the plate is owned by or shared with the user; false when it is unknown, inaccessible to the user,
    /// or Vehicle cannot be reached (fail closed: the plate is personal data).
    /// </summary>
    /// <param name="userId">Booking customer identifier.</param>
    /// <param name="plateNumber">Vehicle license plate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if owned by or shared with the user; otherwise <c>false</c>.</returns>
    Task<bool> IsPlateOwnedByAsync(Guid userId, string plateNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the normalized engine type (<c>gas/oil</c>, <c>ev</c>, or <c>hybrid</c>) of the active vehicle matching <paramref name="plateNumber"/>,
    /// or <c>null</c> when the vehicle does not exist or is inactive.
    /// </summary>
    /// <param name="plateNumber">Vehicle license plate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The normalized engine type string, or <c>null</c> if unavailable.</returns>
    Task<string?> GetEngineTypeByPlateAsync(string plateNumber, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}
