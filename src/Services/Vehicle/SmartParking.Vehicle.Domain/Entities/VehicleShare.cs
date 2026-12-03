using SmartParking.Vehicle.Domain.Enums;

namespace SmartParking.Vehicle.Domain.Entities;

/// <summary>
/// Represents an authorized shared access record for a vehicle (BR-VEH-03).
/// Grants Entry-Only gate access (camera/LPR recognition & automatic barrier opening)
/// to the recipient user without sharing wallet or payment authorization.
/// </summary>
public class VehicleShare
{
    /// <summary>
    /// Unique identifier of the share record.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Identifier of the shared vehicle.
    /// </summary>
    public Guid VehicleId { get; private set; }

    /// <summary>
    /// User identifier of the vehicle owner who granted the share.
    /// </summary>
    public Guid OwnerUserId { get; private set; }

    /// <summary>
    /// User identifier of the recipient user in the Identity database.
    /// </summary>
    public Guid SharedWithUserId { get; private set; }

    /// <summary>
    /// Email of the recipient user.
    /// </summary>
    public string RecipientEmail { get; private set; } = string.Empty;

    /// <summary>
    /// Optional display name or nickname assigned by the owner.
    /// </summary>
    public string? RecipientName { get; private set; }

    /// <summary>
    /// Current status of the vehicle share (Active or Revoked).
    /// </summary>
    public VehicleShareStatus Status { get; private set; } = VehicleShareStatus.Active;

    /// <summary>
    /// Timestamp when the share was created.
    /// </summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// Timestamp when the recipient accepted or accessed the share (defaults to CreatedAt upon instant assignment).
    /// </summary>
    public DateTime? AcceptedAt { get; private set; }

    /// <summary>
    /// Timestamp when the share was revoked by the vehicle owner.
    /// </summary>
    public DateTime? RevokedAt { get; private set; }

    /// <summary>
    /// Navigation property to the shared Vehicle entity.
    /// </summary>
    public Vehicle? Vehicle { get; private set; }

    private VehicleShare() { } // EF Core

    /// <summary>
    /// Creates a new active VehicleShare authorization record.
    /// </summary>
    /// <param name="vehicleId">The vehicle ID.</param>
    /// <param name="ownerUserId">The owner's user ID.</param>
    /// <param name="sharedWithUserId">The recipient's user ID.</param>
    /// <param name="recipientEmail">The recipient's verified email address.</param>
    /// <param name="recipientName">Optional recipient nickname or full name.</param>
    /// <returns>A new <see cref="VehicleShare"/> instance.</returns>
    public static VehicleShare Create(
        Guid vehicleId,
        Guid ownerUserId,
        Guid sharedWithUserId,
        string recipientEmail,
        string? recipientName = null)
    {
        var now = DateTime.UtcNow;
        return new VehicleShare
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicleId,
            OwnerUserId = ownerUserId,
            SharedWithUserId = sharedWithUserId,
            RecipientEmail = recipientEmail.Trim().ToLowerInvariant(),
            RecipientName = recipientName?.Trim(),
            Status = VehicleShareStatus.Active,
            CreatedAt = now,
            AcceptedAt = now // Activated immediately since user is verified in DB
        };
    }

    /// <summary>
    /// Revokes the vehicle sharing access.
    /// </summary>
    public void Revoke()
    {
        Status = VehicleShareStatus.Revoked;
        RevokedAt = DateTime.UtcNow;
    }
}

