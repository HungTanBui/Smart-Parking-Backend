namespace SmartParking.Vehicle.API.DTOs;

/// <summary>
/// POST /api/vehicles. vehicleType: "Car" (default when omitted); other types are rejected for now.
/// engineType: ev | gas/oil (default) | hybrid.
/// </summary>
public record CreateVehicleRequest(
    string? LicensePlate,
    string? VehicleType,
    string? EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool AutoPayment = false
);

/// <summary>
/// PUT /api/vehicles/{id}: full update - send the complete desired state.
/// Omitted text fields are cleared; autoPayment omitted keeps the current value.
/// </summary>
public record UpdateVehicleRequest(
    string? LicensePlate,
    string? VehicleType,
    string? EngineType,
    string? VehicleBrand,
    string? VehicleModel,
    string? CustomName,
    string? VehicleColor,
    bool? AutoPayment = null,
    string? AutoPaymentPin = null
);

/// <summary>Multipart field "file": JPG or PNG.</summary>
public class VehicleFileUploadRequest
{
    public IFormFile? File { get; set; }
}

/// <summary>
/// POST /api/v1/vehicles/{id}/shares: share vehicle access with another registered user by email (BR-VEH-03).
/// </summary>
public record ShareVehicleRequest(
    string RecipientEmail,
    string? RecipientName
);
