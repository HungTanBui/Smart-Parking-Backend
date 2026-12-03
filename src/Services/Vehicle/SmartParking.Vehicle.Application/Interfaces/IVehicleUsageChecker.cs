namespace SmartParking.Vehicle.Application.Interfaces;

/// <summary>
/// OR-USER-08: a vehicle with an open parking session, a future booking or a valid
/// monthly pass must not be deleted. Booking / Parking / Subscription services will
/// provide the real answer; until then the implementation always returns false.
/// </summary>
public interface IVehicleUsageChecker
{
    Task<bool> IsInUseAsync(Guid vehicleId, CancellationToken cancellationToken = default);
}
