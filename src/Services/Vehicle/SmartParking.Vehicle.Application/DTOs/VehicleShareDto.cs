using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Application.DTOs;

/// <summary>
/// Data transfer object representing a vehicle access share record (BR-VEH-03).
/// </summary>
public record VehicleShareDto(
    Guid Id,
    Guid VehicleId,
    string RecipientEmail,
    string? RecipientName,
    string Status,
    DateTime CreatedAt,
    DateTime? AcceptedAt)
{
    /// <summary>
    /// Maps a domain <see cref="VehicleShare"/> entity to <see cref="VehicleShareDto"/>.
    /// </summary>
    /// <param name="share">The vehicle share entity.</param>
    /// <returns>A populated <see cref="VehicleShareDto"/>.</returns>
    public static VehicleShareDto From(VehicleShare share) => new(
        Id: share.Id,
        VehicleId: share.VehicleId,
        RecipientEmail: share.RecipientEmail,
        RecipientName: share.RecipientName,
        Status: share.Status.ToString(),
        CreatedAt: share.CreatedAt,
        AcceptedAt: share.AcceptedAt);
}

/// <summary>
/// Data transfer object returned when pre-checking a recipient user prior to vehicle access sharing.
/// </summary>
/// <param name="UserId">The recipient's user identifier in Identity DB.</param>
/// <param name="Email">The recipient's registered email address.</param>
/// <param name="FullName">The recipient's registered full name.</param>
/// <param name="Role">The recipient's system role (must be "User").</param>
public record CheckRecipientDto(
    Guid UserId,
    string Email,
    string FullName,
    string Role);

