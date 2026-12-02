using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Payment.Tests.UnitTests.Auditing;

// Runs the interceptor through real SaveChanges calls on SQL Server LocalDB (the team's
// integration-test database; SQLite cannot host this model's sequences), so ordering against
// EF's own DetectChanges and the atomic write are exercised. xUnit builds one instance per test, so each test gets its own throwaway DB.
public sealed class StatusAuditSaveChangesTests : IDisposable
{
    private readonly string _connectionString =
        $@"Server=(localdb)\MSSQLLocalDB;Database=SP_Payment_AuditTests_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=true";
    private static readonly Guid LotId = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private sealed class FixedAuditContext : IAuditContext
    {
        public Guid? ActorUserId => Actor;
        public string? ActorRole => "Staff";
        public string? IpAddress => null;
        public string? UserAgent => null;
        public string? CorrelationId => null;
    }

    public StatusAuditSaveChangesTests()
    {
        using var db = Create();
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        using var db = Create();
        db.Database.EnsureDeleted();
    }

    private PaymentDbContext Create()
    {
        var rules = new StatusAuditRules()
            .Track<PaymentTransaction>(AuditModules.Payment, AuditActions.PaymentStatusChange,
                t => t.Id.ToString(), t => t.LotId, t => new { t.TransactionReference, t.Amount });
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseSqlServer(_connectionString)
            .AddInterceptors(new StatusAuditInterceptor(rules, new FixedAuditContext()))
            .Options;
        return new PaymentDbContext(options);
    }

    private static PaymentTransaction NewTransaction() =>
        PaymentTransaction.Create("TX-SAVE", 50_000m, "Phí gửi xe", PaymentMethod.Vnpay, PaymentType.SessionFee, "S-1", Guid.NewGuid(), LotId);

    private List<AuditLog> Rows()
    {
        using var db = Create();
        return db.Set<AuditLog>().AsNoTracking().OrderBy(r => r.Id).ToList();
    }

    [Fact]
    public async Task Create_then_fail_writes_one_row_per_transition_in_the_same_save()
    {
        // Arrange
        var tx = NewTransaction();
        await using (var db = Create())
        {
            db.Add(tx);
            await db.SaveChangesAsync();
        }

        // Act: a later request loads the row and changes its status
        await using (var db = Create())
        {
            var loaded = await db.Set<PaymentTransaction>().SingleAsync(t => t.Id == tx.Id);
            loaded.MarkAsFailed("Ngân hàng từ chối", "24");
            await db.SaveChangesAsync();
        }

        // Assert
        var rows = Rows();
        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(r => r.Action == "payment.status.change" && r.EntityId == tx.Id.ToString() && r.LotId == LotId && r.ActorUserId == Actor);
        var last = JsonDocument.Parse(rows[1].Changes!).RootElement;
        last.GetProperty("before").GetProperty("status").GetString().Should().Be(nameof(PaymentStatus.Pending));
        last.GetProperty("after").GetProperty("status").GetString().Should().Be(nameof(PaymentStatus.Failed));
    }

    [Fact]
    public async Task A_detached_update_reads_the_stored_status_from_the_database()
    {
        // Arrange: stored as Pending, then read without tracking like the repositories do
        var tx = NewTransaction();
        await using (var db = Create())
        {
            db.Add(tx);
            await db.SaveChangesAsync();
        }
        PaymentTransaction detached;
        await using (var db = Create())
            detached = await db.Set<PaymentTransaction>().AsNoTracking().SingleAsync(t => t.Id == tx.Id);

        // Act
        detached.MarkAsFailed("timeout");
        await using (var db = Create())
        {
            db.Update(detached);
            await db.SaveChangesAsync();
        }

        // Assert
        var rows = Rows();
        rows.Should().HaveCount(2);
        var changes = JsonDocument.Parse(rows[1].Changes!).RootElement;
        changes.GetProperty("before").GetProperty("status").GetString().Should().Be(nameof(PaymentStatus.Pending));
        changes.GetProperty("after").GetProperty("status").GetString().Should().Be(nameof(PaymentStatus.Failed));
    }

    [Fact]
    public async Task Saving_without_a_status_change_writes_no_row()
    {
        // Arrange
        var tx = NewTransaction();
        await using (var db = Create())
        {
            db.Add(tx);
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = Create())
        {
            var loaded = await db.Set<PaymentTransaction>().SingleAsync(t => t.Id == tx.Id);
            loaded.RecordReconciliationAttempt("retry");
            await db.SaveChangesAsync();
        }

        // Assert
        Rows().Should().ContainSingle();
    }

    private async Task SeedAsync(params (string Action, AuditOutcome Outcome, Guid? Lot)[] rows)
    {
        await using var db = Create();
        foreach (var (action, outcome, lot) in rows)
            db.Add(AuditLog.Create(new AuditEntry(AuditModules.Payment, action, "X", "1") { Outcome = outcome, LotId = lot },
                new FixedAuditContext(), DateTime.UtcNow));
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Summary_counts_by_action_and_outcome_with_prefix_suffix_and_lot_filters()
    {
        // Arrange
        var otherLot = Guid.NewGuid();
        await SeedAsync(
            ("gate.entry.open", AuditOutcome.Success, LotId),
            ("gate.entry.open", AuditOutcome.Success, LotId),
            ("gate.entry.open", AuditOutcome.Failed, LotId),
            ("gate.entry.hold", AuditOutcome.Denied, LotId),
            ("payment.status.change", AuditOutcome.Success, LotId),
            ("gate.exit.open", AuditOutcome.Success, otherLot));
        await using var db = Create();
        var reader = new AuditLogReader<PaymentDbContext>(db);

        // Act
        var gates = await reader.SummarizeAsync(new AuditLogFilter { ActionPrefix = "gate.", LotId = LotId });
        var statuses = await reader.SummarizeAsync(new AuditLogFilter { ActionSuffix = ".status.change" });
        var page = await reader.QueryAsync(new AuditLogFilter { ActionPrefix = "gate." });

        // Assert
        gates.Total.Should().Be(4);
        gates.Items.Should().Equal(
            new AuditActionCount("gate.entry.hold", "Denied", 1),
            new AuditActionCount("gate.entry.open", "Failed", 1),
            new AuditActionCount("gate.entry.open", "Success", 2));
        statuses.Total.Should().Be(1);
        statuses.Items.Should().ContainSingle(i => i.Action == "payment.status.change");
        page.Items.Should().HaveCount(5).And.OnlyContain(i => i.Action.StartsWith("gate."));
    }
}
