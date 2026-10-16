using System.Text.Json.Serialization;

namespace SmartParking.Vehicle.API.DTOs;

public record AddVehicleRequest(
    [property: JsonPropertyName("licensePlate")]
    string LicensePlate,

    [property: JsonPropertyName("engineType")]
    string? EngineType,

    [property: JsonPropertyName("vehicleBrand")]
    string? VehicleBrand,

    [property: JsonPropertyName("vehicleModel")]
    string? VehicleModel,

    [property: JsonPropertyName("customName")]
    string? CustomName,

    [property: JsonPropertyName("vehicleColor")]
    string? VehicleColor,

    [property: JsonPropertyName("autoPayment")]
    bool AutoPayment = false
);

public record EditVehicleRequest(
    [property: JsonPropertyName("customName")]
    string? CustomName,

    [property: JsonPropertyName("vehicleColor")]
    string? VehicleColor,

    [property: JsonPropertyName("engineType")]
    string? EngineType
);

public class UploadCertificateRequest
{
    public IFormFile? Certificate { get; set; }
}
