namespace SmartParking.Identity.Infrastructure.Authentication;

public class VneidSettings
{
    public const string SectionName = "VneidSettings";

    /// <summary>"Mock" (built-in fake VNeID, Development only) or "Oidc" (a real provider). Empty disables VNeID login.</summary>
    public string Mode { get; init; } = string.Empty;

    /// <summary>OpenID Connect issuer; discovery is read from {Authority}/.well-known/openid-configuration.</summary>
    public string Authority { get; init; } = string.Empty;
    public string ClientId { get; init; } = string.Empty;
    public string ClientSecret { get; init; } = string.Empty;

    /// <summary>Redirect URIs the mock provider accepts (a real provider registers them on its side).</summary>
    public string[] RedirectUris { get; init; } = [];

    public bool IsEnabled =>
        !string.IsNullOrWhiteSpace(Mode) && !string.IsNullOrWhiteSpace(Authority) && !string.IsNullOrWhiteSpace(ClientId);

    public bool IsMock => string.Equals(Mode, "Mock", StringComparison.OrdinalIgnoreCase);
}
