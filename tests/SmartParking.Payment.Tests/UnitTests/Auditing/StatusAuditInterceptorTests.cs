using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Persistence;
using SmartParking.Payment.Persistence.Context;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Payment.Tests.UnitTests.Auditing;

public class StatusAuditInterceptorTests
{
    // The change tracker never opens a connection, so a placeholder SQL Server string is enough.
    private const string NoConnection = "Server=127.0.0.1,1;Database=none;User Id=x;Password=x;TrustServerCertificate=true";

    private sealed class FixedAuditContext : IAuditContext
    {
        public Guid? ActorUserId { get; init; }
        public string? ActorRole { get; init; }
        public string? IpAddress => null;
        public string? UserAgent => null;
        public string? CorrelationId => null;
    }

    private static readonly Guid LotId = Guid.NewGuid();

    private static StatusAuditRules Rules() => new StatusAuditRules()
        .Track<PaymentTransaction>(AuditModules.Payment, AuditActions.PaymentStatusChange,
            t => t.Id.ToString(), t => t.LotId,
            t => new { t.TransactionReference, t.Amount, t.PaymentMethod })
        .Track<WalletTransaction>(AuditModules.Payment, AuditActions.WalletStatusChange,
            w => w.Id.ToString(), _ => null,
            w => new { w.TransactionType, w.Amount, w.ReferenceId });

    private static (PaymentDbContext Db, StatusAuditInterceptor Interceptor) Create(IAuditContext? context = null)
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseSqlServer(NoConnection).Options);
        return (db, new StatusAuditInterceptor(Rules(), context ?? new FixedAuditContext()));
    }

    private static PaymentTransaction NewTransaction() =>
        PaymentTransaction.Create("TX-1", 50_000m, "Phí gửi xe", PaymentMethod.Vnpay, PaymentType.SessionFee, "S-1", Guid.NewGuid(), LotId);

    private static JsonElement Changes(AuditLog row) => JsonDocument.Parse(row.Changes!).RootElement;

    [Fact]
    public void A_new_transaction_is_audited_with_its_first_status()
    {
        var (db, interceptor) = Create();
        var tx = NewTransaction();
        db.Add(tx);

        var rows = interceptor.Collect(db);

        rows.Should().ContainSingle();
        var row = rows[0];
        row.Action.Should().Be("payment.status.change");
        row.Module.Should().Be("payment");
        row.EntityType.Should().Be(nameof(PaymentTransaction));
        row.EntityId.Should().Be(tx.Id.ToString());
        row.LotId.Should().Be(LotId);
        var changes = Changes(row);
        changes.GetProperty("before").ValueKind.Should().Be(JsonValueKind.Null);
        changes.GetProperty("after").GetProperty("status").GetString().Should().Be(tx.Status.ToString());
        changes.GetProperty("after").GetProperty("details").GetProperty("amount").GetDecimal().Should().Be(50_000m);
    }

    [Fact]
    public void A_status_change_on_a_loaded_transaction_records_from_and_to()
    {
        var actor = Guid.NewGuid();
        var (db, interceptor) = Create(new FixedAuditContext { ActorUserId = actor, ActorRole = "Staff" });
        var tx = NewTransaction();
        db.Attach(tx);
        var before = tx.Status;

        tx.MarkAsFailed("Ngân hàng từ chối", "24");
        var rows = interceptor.Collect(db);

        rows.Should().ContainSingle();
        rows[0].ActorUserId.Should().Be(actor);
        rows[0].ActorRole.Should().Be("Staff");
        var changes = Changes(rows[0]);
        changes.GetProperty("before").GetProperty("status").GetString().Should().Be(before.ToString());
        changes.GetProperty("after").GetProperty("status").GetString().Should().Be(PaymentStatus.Failed.ToString());
    }

    [Fact]
    public void Edits_that_keep_the_status_write_nothing()
    {
        var (db, interceptor) = Create();
        var tx = NewTransaction();
        db.Attach(tx);

        tx.RecordReconciliationAttempt("retry");

        interceptor.Collect(db).Should().BeEmpty();
    }

    [Fact]
    public void A_retried_save_does_not_write_the_same_transition_twice()
    {
        var (db, interceptor) = Create();
        var tx = NewTransaction();
        db.Attach(tx);
        tx.MarkAsFailed("timeout");

        interceptor.Collect(db).Should().ContainSingle();
        interceptor.Collect(db).Should().BeEmpty();
    }

    [Fact]
    public void Wallet_rows_stay_admin_only_and_never_copy_bank_details()
    {
        var (db, interceptor) = Create();
        db.Add(WalletTransaction.CreateWithdraw(Guid.NewGuid(), Guid.NewGuid(), 100_000m, 500_000m,
            "Vietcombank", "0123456789", "Nguyen Van A", "Rút tiền"));

        var row = interceptor.Collect(db).Should().ContainSingle().Subject;

        row.Action.Should().Be("wallet.status.change");
        row.LotId.Should().BeNull();
        row.Changes.Should().NotContain("0123456789").And.NotContain("NGUYEN VAN A").And.NotContain("Vietcombank");
    }

    [Fact]
    public async Task A_detached_update_reads_the_previous_status_from_the_row()
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseSqlServer(NoConnection).Options);
        var interceptor = new StatusAuditInterceptor(Rules(), new FixedAuditContext(),
            (_, _, _) => ValueTask.FromResult<object?>(PaymentStatus.Pending));
        var tx = NewTransaction();
        tx.MarkAsFailed("timeout");
        db.Update(tx); // read with AsNoTracking elsewhere, then attached as a whole

        var row = (await interceptor.CollectAsync(db)).Should().ContainSingle().Subject;

        var changes = Changes(row);
        changes.GetProperty("before").GetProperty("status").GetString().Should().Be(nameof(PaymentStatus.Pending));
        changes.GetProperty("after").GetProperty("status").GetString().Should().Be(nameof(PaymentStatus.Failed));
    }

    [Fact]
    public async Task A_detached_update_that_keeps_the_stored_status_writes_nothing()
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseSqlServer(NoConnection).Options);
        var tx = NewTransaction();
        var interceptor = new StatusAuditInterceptor(Rules(), new FixedAuditContext(),
            (_, _, _) => ValueTask.FromResult<object?>(tx.Status));
        db.Update(tx);

        (await interceptor.CollectAsync(db)).Should().BeEmpty();
    }

    [Fact]
    public void Untracked_entity_types_are_ignored()
    {
        var (db, interceptor) = Create();
        db.Add(AuditLog.Create(new AuditEntry("payment", "x", "y", "z"), new FixedAuditContext(), DateTime.UtcNow));

        interceptor.Collect(db).Should().BeEmpty();
    }

    [Fact]
    public void Payment_persistence_attaches_the_interceptor_when_the_audit_context_is_registered()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:PaymentDb"] = NoConnection })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPaymentPersistence(configuration);
        services.AddAuditTrail<PaymentDbContext>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();

        var interceptors = db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()!.Interceptors;
        interceptors.Should().ContainSingle(i => i is StatusAuditInterceptor);
    }
}
