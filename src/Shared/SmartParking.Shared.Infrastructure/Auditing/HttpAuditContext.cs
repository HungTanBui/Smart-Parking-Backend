using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Shared.Infrastructure.Auditing;

/// <summary>
/// Reads the actor from the validated JWT and the client IP from <see cref="ConnectionInfo.RemoteIpAddress"/>,
/// which UseForwardedHeaders has already rewritten from X-Forwarded-For only when the hop is a trusted proxy.
/// Outside a request (background jobs) every value is null, so the row is attributed to the system.
/// </summary>
public sealed class HttpAuditContext(IHttpContextAccessor accessor) : IAuditContext
{
    private HttpContext? Http => accessor.HttpContext;

    public Guid? ActorUserId
    {
        get
        {
            var user = Http?.User;
            var id = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? user?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            return Guid.TryParse(id, out var guid) ? guid : null;
        }
    }

    public string? ActorRole => Http?.User.FindFirst(ClaimTypes.Role)?.Value ?? Http?.User.FindFirst("role")?.Value;

    public string? IpAddress => Http?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => Http?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;

    public string? CorrelationId => Activity.Current?.TraceId.ToString() ?? Http?.TraceIdentifier;
}
