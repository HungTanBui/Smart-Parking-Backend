namespace SmartParking.Vehicle.Domain.Entities;

public class VehicleRegistrationCertificate
{
    public Guid Id { get; private set; }
    public Guid? VehicleId { get; private set; }
    public Guid UserId { get; private set; }
    public string? ImageUrl { get; private set; }
    public string? LicensePlate { get; private set; }
    public string? VehicleBrand { get; private set; }
    public string? VehicleModel { get; private set; }
    public string? VehicleColor { get; private set; }
    public string? EngineNumber { get; private set; }
    public string? ChassisNumber { get; private set; }
    public string? RawOcrData { get; private set; }
    public DateTime UploadedAt { get; private set; }

    // Navigation
    public Vehicle? Vehicle { get; private set; }

    private VehicleRegistrationCertificate() { } // EF Core

    public static VehicleRegistrationCertificate Create(
        Guid userId,
        string? licensePlate,
        string? vehicleBrand,
        string? vehicleModel,
        string? vehicleColor,
        string? engineNumber = null,
        string? chassisNumber = null,
        string? imageUrl = null,
        string? rawOcrData = null,
        Guid? vehicleId = null)
    {
        return new VehicleRegistrationCertificate
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            VehicleId = vehicleId,
            LicensePlate = licensePlate?.Trim(),
            VehicleBrand = vehicleBrand?.Trim(),
            VehicleModel = vehicleModel?.Trim(),
            VehicleColor = vehicleColor?.Trim(),
            EngineNumber = engineNumber?.Trim(),
            ChassisNumber = chassisNumber?.Trim(),
            ImageUrl = imageUrl?.Trim(),
            RawOcrData = rawOcrData,
            UploadedAt = DateTime.UtcNow
        };
    }

    public void LinkToVehicle(Guid vehicleId)
    {
        VehicleId = vehicleId;
    }
}
