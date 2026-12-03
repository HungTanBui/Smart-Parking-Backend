namespace SmartParking.Shared.Infrastructure.Authentication;

public enum SessionValidationResult
{
    /// <summary>The token's session is the user's current session.</summary>
    Valid,

    /// <summary>No session, or the user has logged in elsewhere (session replaced / logged out).</summary>
    Terminated,

    /// <summary>The session store (Redis) cannot be reached, so validity is unknown.</summary>
    Unavailable
}

public interface ISessionValidator
{
    Task<SessionValidationResult> ValidateAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default);
}
