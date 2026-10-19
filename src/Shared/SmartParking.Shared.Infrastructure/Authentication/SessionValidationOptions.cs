namespace SmartParking.Shared.Infrastructure.Authentication;

public class SessionValidationOptions
{
    public const string SectionName = "SessionValidation";

    /// <summary>
    /// When the session store (Redis) is unreachable: false (default) rejects the request
    /// with 503 (fail-closed); true lets the token through and logs a warning each time
    /// (only meant for local development).
    /// </summary>
    public bool AllowWhenRedisUnavailable { get; set; }
}
