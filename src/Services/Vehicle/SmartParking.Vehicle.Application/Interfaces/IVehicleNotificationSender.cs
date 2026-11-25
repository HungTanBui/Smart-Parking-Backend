namespace SmartParking.Vehicle.Application.Interfaces;

/// <summary>
/// Best-effort notification sender delivering vehicle sharing notifications across email and in-app channels (BR-VEH-03).
/// </summary>
public interface IVehicleNotificationSender
{
    /// <summary>
    /// Sends a vehicle share invitation / authorization notification to the recipient user.
    /// Delivers via both Email and In-App real-time notification.
    /// </summary>
    /// <param name="recipientUserId">The recipient's user ID.</param>
    /// <param name="ownerName">The vehicle owner's display name or email.</param>
    /// <param name="licensePlate">The shared vehicle's license plate.</param>
    /// <param name="shareId">The share record ID.</param>
    /// <param name="ct">Cancellation token.</param>
    Task SendVehicleShareGrantedNotificationAsync(
        Guid recipientUserId,
        string ownerName,
        string licensePlate,
        Guid shareId,
        CancellationToken ct = default);

    /// <summary>
    /// Sends a vehicle share revocation notification to the recipient user.
    /// </summary>
    /// <param name="recipientUserId">The recipient's user ID.</param>
    /// <param name="ownerName">The vehicle owner's display name or email.</param>
    /// <param name="licensePlate">The vehicle license plate.</param>
    /// <param name="shareId">The share record ID.</param>
    /// <param name="ct">Cancellation token.</param>
    Task SendVehicleShareRevokedNotificationAsync(
        Guid recipientUserId,
        string ownerName,
        string licensePlate,
        Guid shareId,
        CancellationToken ct = default);
}

