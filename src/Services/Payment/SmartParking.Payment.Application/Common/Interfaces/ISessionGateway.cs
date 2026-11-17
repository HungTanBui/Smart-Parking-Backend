namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Facts about a parking session that a cash fee must match.
/// </summary>
/// <param name="ParkingLotId">Lot the session belongs to.</param>
/// <param name="Fee">Fee in VND the session owes.</param>
public record SessionFeeInfo(Guid ParkingLotId, decimal Fee);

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
}
