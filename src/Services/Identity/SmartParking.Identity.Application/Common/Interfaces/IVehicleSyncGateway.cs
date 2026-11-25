using SmartParking.Identity.Application.Interfaces.Auth;

namespace SmartParking.Identity.Application.Common.Interfaces;

public interface IVehicleSyncGateway
{
    /// <summary>
    /// Asks the Vehicle service to add the citizen's own VNeID vehicles to the user's account.
    /// Best effort: never throws (except on cancellation), so a Vehicle outage cannot block a login.
    /// </summary>
    /// <param name="userId">Signed-in user.</param>
    /// <param name="vehicles">Vehicles from the VNeID ID token.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes when the sync attempt is over.</returns>
    Task SyncVneidVehiclesAsync(Guid userId, IReadOnlyList<VneidVehicle> vehicles, CancellationToken cancellationToken = default);
}
