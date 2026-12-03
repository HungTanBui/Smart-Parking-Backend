using System.Security.Claims;

namespace SmartParking.Vehicle.API.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal principal)
    {
        var id = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
              ?? principal.FindFirst("sub")?.Value
              ?? principal.FindFirst("userId")?.Value;

        return Guid.TryParse(id, out var guid) ? guid : null;
    }
}
