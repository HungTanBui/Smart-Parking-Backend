namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// Asks Vehicle service whether a plate belongs to a user, so a booking cannot be made for someone else's car (B-04).
/// </summary>
public interface IVehicleOwnershipClient
{
    /// <summary>
    /// True when the plate is registered to the user; false when it is unknown, belongs to someone else,
    /// or Vehicle cannot be reached (fail closed: the plate is personal data).
    /// </summary>
    Task<bool> IsPlateOwnedByAsync(Guid userId, string plateNumber, CancellationToken cancellationToken = default);
}
