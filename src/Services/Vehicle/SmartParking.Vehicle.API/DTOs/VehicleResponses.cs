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
