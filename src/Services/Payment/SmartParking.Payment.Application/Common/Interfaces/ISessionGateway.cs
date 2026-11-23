namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Facts about a parking session that a cash fee must match.
/// </summary>
/// <param name="ParkingLotId">Lot the session belongs to.</param>
/// <param name="Fee">Fee in VND the session owes.</param>
public record SessionFeeInfo(Guid ParkingLotId, decimal Fee);

/// <summary>
/// Session reference metadata owned by a parking lot for payment attribution and dashboard display.
/// </summary>
/// <param name="SessionId">Session ID string.</param>
/// <param name="LicensePlate">Vehicle license plate recorded on the session.</param>
/// <param name="VehicleType">Vehicle category.</param>
/// <param name="BodyType">Optional vehicle body or engine type.</param>
/// <param name="EntryAutoAccepted">True if recognized automatically; false if staff entered manually.</param>
/// <param name="HasReservation">True if linked to a reservation.</param>
public sealed record SessionReferenceMetadata(
    string SessionId,
    string LicensePlate,
    string VehicleType,
    string? BodyType,
    bool EntryAutoAccepted,
    bool HasReservation);

/// <summary>
/// Read-only lookup against Session Service.
/// </summary>
public interface ISessionGateway
{
    /// <summary>
    /// Gets the lot and fee of a session, or null when it does not exist or Session cannot be reached (fail closed).
    /// </summary>
    /// <param name="sessionId">Parking session id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<SessionFeeInfo?> GetSessionFeeInfoAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Gets all distinct session ID strings belonging to a parking lot.</summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of session ID strings.</returns>
    Task<IReadOnlyList<string>> GetLotSessionIdsAsync(Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>Gets session metadata items belonging to a parking lot.</summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="SessionReferenceMetadata"/> items.</returns>
    Task<IReadOnlyList<SessionReferenceMetadata>> GetLotSessionDetailsAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default);
}
