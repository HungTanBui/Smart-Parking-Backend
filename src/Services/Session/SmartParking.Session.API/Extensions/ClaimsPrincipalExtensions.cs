using System.Security.Claims;

namespace SmartParking.Session.API.Extensions;

/// <summary>
/// Extensions for ClaimsPrincipal to safely extract user identity attributes.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal principal)
    {
        var id = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
              ?? principal.FindFirst("sub")?.Value
              ?? principal.FindFirst("userId")?.Value;

        return Guid.TryParse(id, out var guid) ? guid : null;
    }

    public static string? GetUserName(this ClaimsPrincipal principal)
    {
        return principal.FindFirst(ClaimTypes.Name)?.Value
            ?? principal.FindFirst("name")?.Value
            ?? principal.FindFirst(ClaimTypes.GivenName)?.Value;
    }

    public static string? GetUserRole(this ClaimsPrincipal principal)
    {
        return principal.FindFirst(ClaimTypes.Role)?.Value
            ?? principal.FindFirst("role")?.Value;
    }
}
