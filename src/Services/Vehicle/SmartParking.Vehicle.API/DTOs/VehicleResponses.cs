using SmartParking.Shared.Contracts.Responses;
using System.Text.Json.Serialization;
using SmartParking.Vehicle.Application.DTOs;

namespace SmartParking.Vehicle.API.DTOs;

/// <summary>
/// id (Guid) identifies the vehicle in the API; vehicleCode ("veh-51h-12345") is for display only.
/// accessRole is always "Owner" for now ("Shared" will come with vehicle sharing).
/// imageUrl points to the protected API endpoint (needs the Bearer token), never to storage.
/// </summary>
public record VehicleResponse(
    Guid Id,
    string VehicleCode,
    string LicensePlate,
    // Internal lookup key; clients only show LicensePlate.
    [property: JsonIgnore] string? NormalizedLicensePlate,
    string VehicleType,
    string EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool AutoPayment,
    bool HasImage,
    string? ImageUrl,
    string AccessRole,
    string? SharedBy,
    DateTime? CreatedAt,
    DateTime? UpdatedAt)
{
    public const string RoutePrefix = "/api/v1/vehicles";

    public static VehicleResponse From(VehicleDto dto) => new(
        dto.Id ?? Guid.Empty,
        dto.VehicleId,
        dto.LicensePlate,
        dto.NormalizedLicensePlate,
        dto.VehicleType,
        dto.EngineType,
        dto.VehicleBrand,
        dto.VehicleModel,
        dto.CustomName,
        dto.VehicleColor,
        dto.AutoPayment,
        dto.HasImage,
        dto.HasImage ? $"{RoutePrefix}/{dto.Id}/image" : null,
        dto.AccessRole,
        dto.SharedBy,
        dto.CreatedAt,
        dto.UpdatedAt);
}

public record CertificateOcrResponse(
    string? LicensePlate,
    string? VehicleBrand,
    string? VehicleModel,
    string? VehicleColor,
    IReadOnlyList<string> NeedsReview
);

/// <summary>
/// Pre-check verification details for a prospective recipient user.
/// </summary>
/// <param name="UserId">User identifier in Identity database.</param>
/// <param name="Email">Registered email address.</param>
/// <param name="FullName">Registered full name.</param>
/// <param name="Role">Account role (must be "User").</param>
public record CheckRecipientResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role)
{
    public static CheckRecipientResponse From(CheckRecipientDto dto) => new(
        dto.UserId,
        dto.Email,
        dto.FullName,
        dto.Role);
}

/// <summary>
/// Simplified vehicle access share response (BR-VEH-03).
/// </summary>
/// <param name="Id">Unique identifier of the share record.</param>
/// <param name="RecipientEmail">Recipient's registered email address.</param>
/// <param name="RecipientName">Recipient's custom display name or nickname.</param>
/// <param name="Status">Access status (Active, Revoked).</param>
/// <param name="CreatedAt">Date and time when access was granted.</param>
public record VehicleShareResponse(
    Guid Id,
    string RecipientEmail,
    string? RecipientName,
    string Status,
    DateTime CreatedAt)
{
    public static VehicleShareResponse From(VehicleShareDto dto) => new(
        dto.Id,
        dto.RecipientEmail,
        dto.RecipientName,
        dto.Status,
        dto.CreatedAt);
}
