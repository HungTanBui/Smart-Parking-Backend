namespace SmartParking.Shared.Contracts.Auditing;

public enum AuditOutcome : byte
{
    Success = 0,
    Denied = 1,
    Failed = 2
}

/// <summary>
/// What a handler wants to record. Actor, IP, user agent and correlation come from <see cref="IAuditContext"/>,
/// never from the request body, so a caller cannot write an entry in someone else's name.
/// </summary>
/// <remarks>
/// <see cref="Before"/> and <see cref="After"/> must hold only an allow-list of fields, already masked with
/// <see cref="PiiMask"/>; passwords, tokens, OTPs and face data never go in.
/// </remarks>
public sealed record AuditEntry(string Module, string Action, string EntityType, string EntityId)
{
    public Guid? LotId { get; init; }
    public string? Reason { get; init; }
    public object? Before { get; init; }
    public object? After { get; init; }
    public AuditOutcome Outcome { get; init; } = AuditOutcome.Success;
    public string? ErrorCode { get; init; }
}

/// <summary>Who is acting and from where, taken from the authenticated request.</summary>
public interface IAuditContext
{
    Guid? ActorUserId { get; }
    string? ActorRole { get; }
    string? IpAddress { get; }
    string? UserAgent { get; }
    string? CorrelationId { get; }
}

/// <summary>
/// Names the person behind an internal service-to-service call (no user token on the request), so the audit row
/// is not attributed to the system. A signed-in user on the request always wins and cannot be replaced.
/// </summary>
public interface IAuditActorOverride
{
    /// <summary>
    /// Uses this actor for every audit row of the current scope that has no signed-in user.
    /// </summary>
    /// <param name="actorUserId">User who performed the action in the calling service.</param>
    /// <param name="actorRole">Role of that user, when the caller knows it.</param>
    void Use(Guid actorUserId, string? actorRole);
}

public interface IAuditTrail
{
    /// <summary>
    /// Stages the entry on the service's DbContext. It is committed by the handler's own SaveChanges,
    /// so the business change and its audit row succeed or fail together.
    /// </summary>
    void Record(AuditEntry entry);

    /// <summary>
    /// Writes the entry immediately in its own scope (denied or failed attempts). Never throws:
    /// a broken audit write must not turn a 404 into a 500.
    /// </summary>
    Task WriteNowAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}
