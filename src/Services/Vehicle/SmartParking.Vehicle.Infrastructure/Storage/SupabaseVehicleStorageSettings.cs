namespace SmartParking.Vehicle.Infrastructure.Storage;

/// <summary>
/// Same "SupabaseSettings" section and .env variables as the avatar storage
/// (SUPABASE_URL, SUPABASE_SERVICE_ROLE_KEY), plus a dedicated PRIVATE bucket
/// for vehicle images (SUPABASE_VEHICLE_BUCKET, default "vehicle-images").
/// </summary>
public class SupabaseVehicleStorageSettings
{
    public const string SectionName = "SupabaseSettings";

    public string Url { get; set; } = string.Empty;
    public string ServiceRoleKey { get; set; } = string.Empty;
    public string VehicleBucket { get; set; } = "vehicle-images";

    /// <summary>False when values are empty or still the template placeholders.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Url) &&
        !string.IsNullOrWhiteSpace(ServiceRoleKey) &&
        !string.IsNullOrWhiteSpace(VehicleBucket) &&
        !Url.Contains("your-project-id", StringComparison.OrdinalIgnoreCase) &&
        !ServiceRoleKey.StartsWith("your-", StringComparison.OrdinalIgnoreCase);
}
