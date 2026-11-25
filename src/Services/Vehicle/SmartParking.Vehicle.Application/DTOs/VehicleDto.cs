using SmartParking.Vehicle.Application.Common.Access;

namespace SmartParking.Vehicle.Application.DTOs;

/// <summary>
/// VehicleId is the display code ("veh-51h-12345"); Id (Guid) is the identifier used by the API.
/// </summary>
public record VehicleDto(
    string VehicleId,
    string LicensePlate,
    string EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool AutoPayment = false,
    Guid? Id = null,
    bool IsActive = true,
    string? NormalizedLicensePlate = null,
    string VehicleType = "Car",
    bool HasImage = false,
    string AccessRole = VehicleAccessRoles.Owner,
    string? SharedBy = null,
    DateTime? CreatedAt = null,
    DateTime? UpdatedAt = null)
{
    /// <summary>
    /// Creates a <see cref="VehicleDto"/> from a domain <see cref="Domain.Entities.Vehicle"/> entity.
    /// </summary>
    /// <param name="vehicle">The vehicle entity.</param>
    /// <param name="currentUserId">Current caller user identifier.</param>
    /// <param name="sharedBy">Optional owner display label when accessed via share.</param>
    /// <returns>The mapped <see cref="VehicleDto"/>.</returns>
    public static VehicleDto From(Domain.Entities.Vehicle vehicle, Guid currentUserId, string? sharedBy = null) => new(
        VehicleId: vehicle.VehicleCode,
        LicensePlate: vehicle.LicensePlate,
        EngineType: Domain.Constants.EngineTypes.Normalize(vehicle.EngineType),
        VehicleBrand: vehicle.VehicleBrand,
        VehicleModel: vehicle.VehicleModel,
        CustomName: vehicle.CustomName,
        VehicleColor: vehicle.VehicleColor,
        AutoPayment: vehicle.UserId == currentUserId && vehicle.AutoPayment,
        Id: vehicle.Id,
        IsActive: vehicle.IsActive,
        NormalizedLicensePlate: vehicle.NormalizedLicensePlate,
        VehicleType: vehicle.VehicleType.ToString(),
        HasImage: vehicle.HasImage,
        AccessRole: VehicleAccess.GetAccessRole(vehicle, currentUserId),
        SharedBy: sharedBy,
        CreatedAt: vehicle.CreatedAt,
        UpdatedAt: vehicle.UpdatedAt);
}
