namespace SmartParking.Vehicle.Application.Common.Settings;

public class VehicleSettings
{
    public const string SectionName = "VehicleSettings";

    /// <summary>BR-VEH-01: maximum active vehicles per personal account.</summary>
    public int MaxVehiclesPerUser { get; set; } = 10;

    /// <summary>
    /// Owner of the sample vehicles seeded in Development (an existing Identity user id).
    /// Empty = no seed.
    /// </summary>
    public string? SeedOwnerUserId { get; set; }

    /// <summary>Maximum vehicle image size in bytes (5MB).</summary>
    public const int MaxImageBytes = 5 * 1024 * 1024;
}
