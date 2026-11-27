namespace SmartParking.Identity.API.Extensions;

public static class HttpContextExtensions
{
    public static string GetClientIpAddress(this HttpContext httpContext)
    {
        // UseForwardedHeaders has already applied X-Forwarded-For when the hop is a trusted proxy;
        // reading the header here would let any caller choose the IP stored in sessions and audit rows.

        return httpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";
    }

    public static string GetUserAgent(this HttpContext httpContext)
    {
        var userAgent = httpContext.Request.Headers["User-Agent"].FirstOrDefault();
        return string.IsNullOrWhiteSpace(userAgent) ? "Unknown" : userAgent;
    }

    public static Guid? GetUserId(this System.Security.Claims.ClaimsPrincipal principal)
    {
        var id = principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
              ?? principal.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value
              ?? principal.FindFirst("sub")?.Value;

        return Guid.TryParse(id, out var guid) ? guid : null;
    }
}
