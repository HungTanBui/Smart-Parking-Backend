namespace SmartParking.Shared.Contracts.Auditing;

/// <summary>
/// Read filter. Paging is keyset on Id (newest first): pass the previous page's <see cref="AuditLogPage.NextBeforeId"/>.
/// </summary>
public sealed record AuditLogFilter
{
    public const int MaxPageSize = 100;
    public const int MaxRangeDays = 90;

    public DateTime? FromUtc { get; init; }
    public DateTime? ToUtc { get; init; }
    public Guid? LotId { get; init; }
    public Guid? ActorUserId { get; init; }
    public string? Action { get; init; }
    public string? EntityType { get; init; }
    public string? EntityId { get; init; }
    public AuditOutcome? Outcome { get; init; }
    public long? BeforeId { get; init; }
    public int PageSize { get; init; } = 20;

    /// <summary>Clamps the window (default last 7 days, at most 90) and page size so one call cannot scan the table.</summary>
    public AuditLogFilter Normalize(DateTime nowUtc)
    {
        var to = ToUtc ?? nowUtc;
        var from = FromUtc ?? to.AddDays(-7);
        if (from > to) (from, to) = (to, from);
        if (to - from > TimeSpan.FromDays(MaxRangeDays)) from = to.AddDays(-MaxRangeDays);
        return this with { FromUtc = from, ToUtc = to, PageSize = Math.Clamp(PageSize, 1, MaxPageSize) };
    }
}

public sealed record AuditLogDto(
    long Id,
    DateTime OccurredAtUtc,
    Guid? ActorUserId,
    string? ActorRole,
    Guid? LotId,
    string Module,
    string Action,
    string EntityType,
    string EntityId,
    string Outcome,
    string? ErrorCode,
    string? Reason,
    string? IpAddress,
    string? UserAgent,
    string? CorrelationId,
    string? Changes);

public sealed record AuditLogPage(IReadOnlyList<AuditLogDto> Items, long? NextBeforeId);

public interface IAuditLogReader
{
    /// <summary>List view: <see cref="AuditLogDto.Changes"/> is left null to keep pages light.</summary>
    Task<AuditLogPage> QueryAsync(AuditLogFilter filter, CancellationToken cancellationToken = default);

    Task<AuditLogDto?> GetAsync(long id, CancellationToken cancellationToken = default);
}
