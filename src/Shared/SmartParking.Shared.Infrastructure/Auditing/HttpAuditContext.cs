using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Shared.Infrastructure.Auditing;

/// <summary>
/// Reads the actor from the validated JWT and the client IP from <see cref="ConnectionInfo.RemoteIpAddress"/>,
/// which UseForwardedHeaders has already rewritten from X-Forwarded-For only when the hop is a trusted proxy.
/// Outside a request (background jobs) every value is null, so the row is attributed to the system, unless an
/// internal call named its actor through <see cref="IAuditActorOverride"/>.
/// </summary>
/// <param name="accessor">Gives access to the current HTTP request, if any.</param>
public sealed class HttpAuditContext(IHttpContextAccessor accessor) : IAuditContext, IAuditActorOverride
{
    private Guid? _overrideUserId;
    private string? _overrideRole;

    private HttpContext? Http => accessor.HttpContext;

    /// <summary>
    /// User id from the validated JWT; otherwise the actor named by an internal call; otherwise null.
    /// </summary>
    public Guid? ActorUserId => TokenUserId ?? _overrideUserId;

    /// <summary>
    /// Role from the validated JWT; otherwise the role named by an internal call (only when no JWT user is present).
    /// </summary>
    public string? ActorRole => TokenUserId.HasValue ? TokenRole : _overrideRole;

    private Guid? TokenUserId
    {
        get
        {
            var user = Http?.User;
            var id = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? user?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            return Guid.TryParse(id, out var guid) ? guid : null;
        }
    }

    private string? TokenRole => Http?.User.FindFirst(ClaimTypes.Role)?.Value ?? Http?.User.FindFirst("role")?.Value;

    /// <summary>
    /// Names the actor of an internal call; ignored for an empty id, and never replaces a signed-in user.
    /// </summary>
    /// <param name="actorUserId">User who performed the action in the calling service.</param>
    /// <param name="actorRole">Role of that user, when known.</param>
    public void Use(Guid actorUserId, string? actorRole)
    {
        if (actorUserId == Guid.Empty)
            return;
        _overrideUserId = actorUserId;
        _overrideRole = string.IsNullOrWhiteSpace(actorRole) ? null : actorRole;
    }

    public string? IpAddress => Http?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => Http?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;

    public string? CorrelationId => Activity.Current?.TraceId.ToString() ?? Http?.TraceIdentifier;
}
