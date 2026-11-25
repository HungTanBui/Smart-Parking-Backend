using SmartParking.Vehicle.Application.Interfaces;
using System.Collections.Concurrent;

namespace SmartParking.Vehicle.Tests.Infrastructure;

/// <summary>
/// Record of a delivered test notification.
/// </summary>
public record SentVehicleNotification(Guid RecipientUserId, string OwnerName, string LicensePlate, Guid ShareId, string Type);

/// <summary>
/// In-memory fake of <see cref="IVehicleNotificationSender"/> for testing.
/// </summary>
public class FakeVehicleNotificationSender : IVehicleNotificationSender
{
    public ConcurrentBag<SentVehicleNotification> SentNotifications { get; } = new();

    /// <inheritdoc/>
    public Task SendVehicleShareGrantedNotificationAsync(
        Guid recipientUserId,
        string ownerName,
        string licensePlate,
        Guid shareId,
        CancellationToken ct = default)
    {
        SentNotifications.Add(new SentVehicleNotification(recipientUserId, ownerName, licensePlate, shareId, "Granted"));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task SendVehicleShareRevokedNotificationAsync(
        Guid recipientUserId,
        string ownerName,
        string licensePlate,
        Guid shareId,
        CancellationToken ct = default)
    {
        SentNotifications.Add(new SentVehicleNotification(recipientUserId, ownerName, licensePlate, shareId, "Revoked"));
        return Task.CompletedTask;
    }
}

