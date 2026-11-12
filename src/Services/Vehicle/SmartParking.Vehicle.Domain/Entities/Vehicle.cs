using SmartParking.Vehicle.Domain.Constants;
using SmartParking.Vehicle.Domain.Enums;

namespace SmartParking.Vehicle.Domain.Entities;

public class Vehicle
{
    public Guid Id { get; private set; }

    /// <summary>
    /// User-friendly string identifier (e.g. "veh-51h-12345") matching API contracts.
    /// </summary>
    public string VehicleCode { get; private set; } = string.Empty;

    /// <summary>
    /// Owner user ID extracted from JWT token.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Formatted display license plate (e.g. "51H-123.45").
    /// </summary>
    public string LicensePlate { get; private set; } = string.Empty;

    /// <summary>
    /// Uppercase alphanumeric without punctuation (e.g. "51H12345") for fast unique search.
    /// </summary>
    public string NormalizedLicensePlate { get; private set; } = string.Empty;

    /// <summary>
    /// Engine type (e.g. "ev", "gas/oil", "hybrid").
    /// </summary>
    public string EngineType { get; private set; } = EngineTypes.GasOil;

    public string? VehicleBrand { get; private set; }
    public string? VehicleModel { get; private set; }
    public string? CustomName { get; private set; }
    public string? VehicleColor { get; private set; }
    public VehicleType VehicleType { get; private set; } = VehicleType.Car;
    public bool AutoPayment { get; private set; }

    /// <summary>
    /// Object path of the vehicle image in private storage (e.g. "vehicles/{id}/{guid}.jpg").
    /// Never returned by the API; the image is served through the API after an access check.
    /// </summary>
    public string? ImageObjectPath { get; private set; }

    public bool HasImage => !string.IsNullOrEmpty(ImageObjectPath);

    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public DateTime? DeletedAt { get; private set; }

    // Navigation
    private readonly List<VehicleRegistrationCertificate> _certificates = new();
    public IReadOnlyCollection<VehicleRegistrationCertificate> Certificates => _certificates.AsReadOnly();

    private readonly List<VehicleShare> _shares = new();
    public IReadOnlyCollection<VehicleShare> Shares => _shares.AsReadOnly();

    private Vehicle() { } // EF Core

    public static Vehicle Create(
        Guid userId,
        string licensePlate,
        string normalizedLicensePlate,
        string vehicleCode,
        string? engineType = null,
        string? vehicleBrand = null,
        string? vehicleModel = null,
        string? customName = null,
        string? vehicleColor = null,
        VehicleType vehicleType = VehicleType.Car,
        bool autoPayment = false)
    {
        return new Vehicle
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            LicensePlate = licensePlate.Trim(),
            NormalizedLicensePlate = normalizedLicensePlate.Trim().ToUpperInvariant(),
            VehicleCode = vehicleCode.Trim(),
            EngineType = EngineTypes.Normalize(engineType),
            VehicleBrand = vehicleBrand?.Trim(),
            VehicleModel = vehicleModel?.Trim(),
            CustomName = customName?.Trim(),
            VehicleColor = vehicleColor?.Trim(),
            VehicleType = vehicleType,
            AutoPayment = autoPayment,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Full update (PUT): replaces every editable field. The plate may change; VehicleCode follows it.
    /// autoPayment = null keeps the current value.
    /// </summary>
    public void UpdateDetails(
        string licensePlate,
        string normalizedLicensePlate,
        string vehicleCode,
        VehicleType vehicleType,
        string? engineType,
        string? vehicleBrand,
        string? vehicleModel,
        string? customName,
        string? vehicleColor,
        bool? autoPayment)
    {
        LicensePlate = licensePlate.Trim();
        NormalizedLicensePlate = normalizedLicensePlate.Trim().ToUpperInvariant();
        VehicleCode = vehicleCode.Trim();
        VehicleType = vehicleType;
        EngineType = EngineTypes.Normalize(engineType);
        VehicleBrand = Clean(vehicleBrand);
        VehicleModel = Clean(vehicleModel);
        CustomName = Clean(customName);
        VehicleColor = Clean(vehicleColor);
        if (autoPayment.HasValue)
        {
            AutoPayment = autoPayment.Value;
        }

        UpdatedAt = DateTime.UtcNow;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public void UpdateInformation(string? customName, string? vehicleColor, string? engineType)
    {
        if (customName != null)
        {
            CustomName = string.IsNullOrWhiteSpace(customName) ? null : customName.Trim();
        }

        if (vehicleColor != null)
        {
            VehicleColor = string.IsNullOrWhiteSpace(vehicleColor) ? null : vehicleColor.Trim();
        }

        if (!string.IsNullOrWhiteSpace(engineType))
        {
            EngineType = EngineTypes.Normalize(engineType);
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public void SetAutoPayment(bool enabled)
    {
        AutoPayment = enabled;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetVehicleType(VehicleType vehicleType)
    {
        VehicleType = vehicleType;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetBrandAndModel(string? brand, string? model)
    {
        if (!string.IsNullOrWhiteSpace(brand))
        {
            VehicleBrand = brand.Trim();
        }

        if (!string.IsNullOrWhiteSpace(model))
        {
            VehicleModel = model.Trim();
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public void SetImage(string imageObjectPath)
    {
        ImageObjectPath = imageObjectPath;
        UpdatedAt = DateTime.UtcNow;
    }

    public void RemoveImage()
    {
        ImageObjectPath = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Deactivate()
    {
        IsActive = false;
        DeletedAt = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Activate()
    {
        IsActive = true;
        DeletedAt = null;
        UpdatedAt = DateTime.UtcNow;
    }
}
