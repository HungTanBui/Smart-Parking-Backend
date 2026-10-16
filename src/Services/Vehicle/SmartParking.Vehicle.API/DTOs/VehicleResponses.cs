using System.Text.Json.Serialization;

namespace SmartParking.Vehicle.API.DTOs;

public record ApiResponse
{
    [JsonPropertyName("status")]
    public int Status { get; init; }

    [JsonPropertyName("success")]
    public bool Success { get; init; }

    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;

    public static ApiResponse Ok(string message = "Success", int status = 200) =>
        new() { Status = status, Success = true, Message = message };

    public static ApiResponse Fail(string message, int status = 400) =>
        new() { Status = status, Success = false, Message = message };
}

public record ApiResponse<T> : ApiResponse
{
    [JsonPropertyName("data")]
    public T? Data { get; init; }

    public static ApiResponse<T> Ok(T data, string message = "Success", int status = 200) =>
        new() { Status = status, Success = true, Message = message, Data = data };
}

public record EditVehicleResponse(
    [property: JsonPropertyName("status")]
    int Status,

    [property: JsonPropertyName("success")]
    bool Success,

    [property: JsonPropertyName("vehicleId")]
    string VehicleId,

    [property: JsonPropertyName("licensePlate")]
    string LicensePlate,

    [property: JsonPropertyName("engineType")]
    string EngineType,

    [property: JsonPropertyName("vehicleBrand")]
    string? VehicleBrand,

    [property: JsonPropertyName("vehicleModel")]
    string? VehicleModel,

    [property: JsonPropertyName("customName")]
    string? CustomName,

    [property: JsonPropertyName("vehicleColor")]
    string? VehicleColor
);

public record CertificateOcrResponse(
    [property: JsonPropertyName("status")]
    int Status,

    [property: JsonPropertyName("licensePlate")]
    string LicensePlate,

    [property: JsonPropertyName("vehicleBrand")]
    string? VehicleBrand,

    [property: JsonPropertyName("vehicleModel")]
    string? VehicleModel,

    [property: JsonPropertyName("vehicleColor")]
    string? VehicleColor
);
