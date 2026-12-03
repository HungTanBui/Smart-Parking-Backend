namespace SmartParking.Identity.Infrastructure.Storage;

public class SupabaseStorageSettings
{
    public const string SectionName = "SupabaseSettings";

    public string Url { get; set; } = string.Empty;
    public string ServiceRoleKey { get; set; } = string.Empty;
    public string StorageBucket { get; set; } = "avatars";
}
