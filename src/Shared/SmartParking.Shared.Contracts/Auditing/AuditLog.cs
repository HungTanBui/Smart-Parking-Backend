using System.Text.Json;

namespace SmartParking.Shared.Contracts.Auditing;

/// <summary>
/// Append-only audit row. Every service that records admin/manager actions owns one AuditLogs table
/// in its own database; the database triggers in <see cref="AuditLogSql"/> reject updates and early deletes.
/// </summary>
public sealed class AuditLog
{
    public const int MaxChangesLength = 8000;
    public const int MaxReasonLength = 500;
    public const int MaxUserAgentLength = 256;

    private static readonly JsonSerializerOptions ChangesJson = new(JsonSerializerDefaults.Web);

    public long Id { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string? ActorRole { get; private set; }
    public Guid? LotId { get; private set; }
    public string Module { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public string EntityId { get; private set; } = string.Empty;
    public AuditOutcome Outcome { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? Reason { get; private set; }
    public string? Changes { get; private set; }
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }
    public string? CorrelationId { get; private set; }

    private AuditLog() { }

    public static AuditLog Create(AuditEntry entry, IAuditContext context, DateTime occurredAtUtc) => new()
    {
        OccurredAtUtc = occurredAtUtc,
        ActorUserId = context.ActorUserId,
        ActorRole = Cut(context.ActorRole, 30),
        LotId = entry.LotId,
        Module = Cut(entry.Module, 30)!,
        Action = Cut(entry.Action, 60)!,
        EntityType = Cut(entry.EntityType, 60)!,
        EntityId = Cut(entry.EntityId, 64)!,
        Outcome = entry.Outcome,
        ErrorCode = Cut(entry.ErrorCode, 50),
        Reason = Cut(StripControl(entry.Reason), MaxReasonLength),
        Changes = SerializeChanges(entry.Before, entry.After),
        IpAddress = Cut(context.IpAddress, 45),
        UserAgent = Cut(StripControl(context.UserAgent), MaxUserAgentLength),
        CorrelationId = Cut(context.CorrelationId, 64)
    };

    public static string? SerializeChanges(object? before, object? after)
    {
        if (before is null && after is null)
            return null;

        var json = JsonSerializer.Serialize(new { before, after }, ChangesJson);
        // An oversized diff would bloat a table that can never be trimmed early; keep the row, drop the payload.
        return json.Length <= MaxChangesLength ? json : "{\"truncated\":true}";
    }

    private static string? Cut(string? value, int max) =>
        value is null ? null : value.Length <= max ? value : value[..max];

    // Reasons and user agents are free text; control characters would let a caller forge extra lines in exports.
    private static string? StripControl(string? value) =>
        value is null ? null : new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
}
