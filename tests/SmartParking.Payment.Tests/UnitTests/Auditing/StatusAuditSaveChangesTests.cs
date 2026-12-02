using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Payment.Persistence.Repositories;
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

    /// <summary>
    /// A cash refund claimed with ExecuteUpdate and then marked paid out on the tracked entity still gets its status row.
    /// </summary>
    /// <returns>The completed task.</returns>
    [Fact]
    public async Task Cash_refund_claimed_with_a_conditional_update_still_writes_its_status_row()
    {
        // Arrange: a pending cash refund, loaded tracked like MarkCashRefundPaidOutHandler does
        var original = NewTransaction();
        var refund = PaymentTransaction.CreateCashRefund(original, 20_000m, "Hủy phiên");
        await using (var db = Create())
        {
            db.Add(refund);
            await db.SaveChangesAsync();
        }

        // Act: claim with ExecuteUpdate (bypasses the interceptor), then mark paid out and save
        await using (var db = Create())
        {
            var repo = new PaymentRepository(db);
            var loaded = await repo.GetByIdAsync(refund.Id);
            (await repo.TryClaimCashRefundAsync(refund.Id)).Should().BeTrue();
            loaded!.MarkCashRefundPaidOut(Guid.NewGuid(), null).Should().BeTrue();
            repo.Update(loaded);
            await db.SaveChangesAsync();
        }

        // Assert: the tracked entity keeps its loaded status as the original value, so the change is audited
        var rows = Rows();
        rows.Should().HaveCount(2);
        var changes = JsonDocument.Parse(rows[1].Changes!).RootElement;
        changes.GetProperty("before").GetProperty("status").GetString().Should().Be(nameof(PaymentStatus.Pending));
        changes.GetProperty("after").GetProperty("status").GetString().Should().Be(nameof(PaymentStatus.Completed));
    }

    /// <summary>
    /// After a failed save the caller gives up, so a later save must not write the abandoned transition.
    /// </summary>
    /// <returns>The completed task.</returns>
    [Fact]
    public async Task A_failed_save_leaves_no_audit_row_behind_for_a_later_save()
    {
        // Arrange
        var tx = NewTransaction();
        await using (var db = Create())
        {
            db.Add(tx);
            await db.SaveChangesAsync();
        }

        await using (var db = Create())
        {
            var loaded = await db.Set<PaymentTransaction>().SingleAsync(t => t.Id == tx.Id);
            loaded.MarkAsFailed("timeout");
            var duplicate = PaymentTransaction.Create("TX-SAVE", 1_000m, "Trùng mã", PaymentMethod.Cash, PaymentType.SessionFee, "S-2", null, LotId);
            db.Add(duplicate);

            // Act: the save fails on the unique reference; the caller gives the status change up and saves other work
            var save = async () => await db.SaveChangesAsync();
            await save.Should().ThrowAsync<DbUpdateException>();
            db.Entry(duplicate).State = EntityState.Detached;
            await db.Entry(loaded).ReloadAsync();
            db.Add(PaymentTransaction.Create("TX-OTHER", 2_000m, "Khác", PaymentMethod.Cash, PaymentType.SessionFee, "S-3", null, LotId));
            await db.SaveChangesAsync();
        }

        // Assert: only the two inserts are audited; nothing says the first transaction failed
        var rows = Rows();
        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(r => r.Changes!.Contains("\"status\":\"Pending\"") && !r.Changes.Contains("Failed"));
    }

    /// <summary>
    /// Saving the same change again after a failed save writes its transition exactly once.
    /// </summary>
    /// <returns>The completed task.</returns>
    [Fact]
    public async Task Saving_again_after_a_failed_save_writes_the_transition_once()
    {
        // Arrange
        var tx = NewTransaction();
        await using (var db = Create())
        {
            db.Add(tx);
            await db.SaveChangesAsync();
        }

        await using (var db = Create())
        {
            var loaded = await db.Set<PaymentTransaction>().SingleAsync(t => t.Id == tx.Id);
            loaded.MarkAsFailed("timeout");
            var duplicate = PaymentTransaction.Create("TX-SAVE", 1_000m, "Trùng mã", PaymentMethod.Cash, PaymentType.SessionFee, "S-2", null, LotId);
            db.Add(duplicate);
            var save = async () => await db.SaveChangesAsync();
            await save.Should().ThrowAsync<DbUpdateException>();

            // Act: drop the offending row and save the same status change again
            db.Entry(duplicate).State = EntityState.Detached;
            await db.SaveChangesAsync();
        }

        // Assert
        var rows = Rows();
        rows.Should().HaveCount(2);
        rows.Count(r => r.Changes!.Contains("Failed")).Should().Be(1);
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
