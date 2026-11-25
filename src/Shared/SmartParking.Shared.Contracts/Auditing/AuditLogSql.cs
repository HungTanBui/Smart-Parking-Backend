namespace SmartParking.Shared.Contracts.Auditing;

/// <summary>
/// Triggers every service migration installs on its AuditLogs table. They stop application bugs and
/// casual edits; a sysadmin login can still disable them, so they are not proof against a DBA.
/// </summary>
public static class AuditLogSql
{
    /// <summary>Rows younger than this cannot be deleted (Owner decision 25/11: delete only, after 12 months).</summary>
    public const int RetentionMonths = 12;

    public const string CreateTriggers = """
        EXEC(N'CREATE TRIGGER dbo.TR_AuditLogs_NoUpdate ON dbo.AuditLogs AFTER UPDATE AS
        BEGIN
            SET NOCOUNT ON;
            THROW 51000, ''AuditLogs is append-only.'', 1;
        END');
        EXEC(N'CREATE TRIGGER dbo.TR_AuditLogs_NoEarlyDelete ON dbo.AuditLogs AFTER DELETE AS
        BEGIN
            SET NOCOUNT ON;
            IF EXISTS (SELECT 1 FROM deleted WHERE OccurredAtUtc > DATEADD(MONTH, -12, SYSUTCDATETIME()))
                THROW 51001, ''AuditLogs rows younger than 12 months cannot be deleted.'', 1;
        END');
        """;

    public const string DropTriggers = """
        DROP TRIGGER IF EXISTS dbo.TR_AuditLogs_NoUpdate;
        DROP TRIGGER IF EXISTS dbo.TR_AuditLogs_NoEarlyDelete;
        """;
}
