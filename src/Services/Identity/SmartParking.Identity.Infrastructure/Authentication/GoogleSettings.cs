namespace SmartParking.Identity.Infrastructure.Authentication;

public class GoogleSettings
{
    public const string SectionName = "GoogleSettings";
    public string ClientId { get; init; } = string.Empty;
}
