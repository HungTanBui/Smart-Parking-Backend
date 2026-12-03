using MassTransit;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Payment.Persistence.Context;

/// <summary>
/// Database context for the Payment microservice.
/// </summary>
public class PaymentDbContext : DbContext
{
    /// <summary>
    /// Initializes a new instance of PaymentDbContext.
    /// </summary>
    /// <param name="options">DbContext options.</param>
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options)
    {
    }

    /// <summary>
    /// Gets the PaymentTransactions DbSet.
    /// </summary>
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();

    /// <summary>
    /// Gets the Wallets DbSet.
    /// </summary>
    public DbSet<Wallet> Wallets => Set<Wallet>();

    /// <summary>
    /// Gets the WalletTransactions DbSet.
    /// </summary>
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();

    /// <summary>
    /// Gets the LoyaltyTransactions DbSet.
    /// </summary>
    public DbSet<LoyaltyTransaction> LoyaltyTransactions => Set<LoyaltyTransaction>();

    /// <summary>
    /// Gets the LoyaltyVouchers DbSet.
    /// </summary>
    public DbSet<LoyaltyVoucher> LoyaltyVouchers => Set<LoyaltyVoucher>();

    /// <summary>
    /// Gets the PaymentReceipts DbSet.
    /// </summary>
    public DbSet<PaymentReceipt> PaymentReceipts => Set<PaymentReceipt>();

    /// <summary>
    /// Gets the VatInvoices DbSet.
    /// </summary>
    public DbSet<VatInvoice> VatInvoices => Set<VatInvoice>();

    /// <summary>
    /// Gets the InvoiceAuditLogs DbSet.
    /// </summary>
    public DbSet<InvoiceAuditLog> InvoiceAuditLogs => Set<InvoiceAuditLog>();

    /// <summary>
    /// Configures global conventions for entity properties.
    /// </summary>
    /// <param name="configurationBuilder">The model configuration builder.</param>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>
    /// Configures model entity mappings.
    /// </summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new AuditLogConfiguration());

        modelBuilder.HasSequence<long>("VatInvoiceNumberSeq", "dbo")
            .StartsAt(1)
            .IncrementsBy(1);

        modelBuilder.HasSequence<long>("PaymentReceiptNumberSeq", "dbo")
            .StartsAt(1)
            .IncrementsBy(1);

        // MassTransit EF outbox/inbox: events leave with the payment row they describe, and redelivered messages are skipped.
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
        base.OnModelCreating(modelBuilder);
    }
}
