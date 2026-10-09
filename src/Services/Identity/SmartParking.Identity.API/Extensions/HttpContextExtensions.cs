namespace SmartParking.Identity.API.Extensions;

public static class HttpContextExtensions
{
    public static string GetClientIpAddress(this HttpContext httpContext)
    {
        var forwardedHeader = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwardedHeader))
        {
            var ip = forwardedHeader.Split(',')[0].Trim();
            if (!string.IsNullOrWhiteSpace(ip))
            {
                return ip;
            }
        }

        return httpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";
    }

    public static string GetUserAgent(this HttpContext httpContext)
    {
        var userAgent = httpContext.Request.Headers["User-Agent"].FirstOrDefault();
        return string.IsNullOrWhiteSpace(userAgent) ? "Unknown" : userAgent;
    }
}
