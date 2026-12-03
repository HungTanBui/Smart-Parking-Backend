using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Common.Interfaces;

/// <summary>
/// Command payload sent to the barrier controller when opening an entry gate.
/// </summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="LicensePlate">Formatted license plate of the entering vehicle.</param>
/// <param name="Reason">Why the barrier was triggered automatically.</param>
/// <param name="ReservationCode">Matched reservation code, if any.</param>
public sealed record BarrierOpenCommand(
    Guid ParkingLotId,
    string LicensePlate,
    BarrierTriggerReason Reason,
    string? ReservationCode = null);

/// <summary>
/// Outcome of an entry barrier open request.
/// </summary>
/// <param name="Opened">True if the barrier open command succeeded (or was simulated).</param>
/// <param name="Message">Human-readable status message for the operator screen.</param>
public sealed record BarrierOpenResult(bool Opened, string Message);

/// <summary>
/// Port for controlling the physical or simulated entry barrier (US-5.2).
/// </summary>
public interface IBarrierGateway
{
    /// <summary>
    /// Sends an open command to the entry barrier for the specified lot and vehicle.
    /// </summary>
    /// <param name="command">The barrier open command details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The result indicating whether the barrier opened and the staff status message.</returns>
    Task<BarrierOpenResult> OpenEntryBarrierAsync(BarrierOpenCommand command, CancellationToken cancellationToken = default);
}
