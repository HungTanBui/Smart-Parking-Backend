using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Session.Persistence.Context;

public class SessionDbContext : DbContext
{
    public SessionDbContext(DbContextOptions<SessionDbContext> options) : base(options)
    {
    }

    public DbSet<ParkingSession> ParkingSessions => Set<ParkingSession>();

    /// <summary>Gets retained lost-ticket document metadata.</summary>
    public DbSet<LostTicketDocument> LostTicketDocuments => Set<LostTicketDocument>();

    /// <summary>Gets the outbox table storing pending check-out synchronization tasks.</summary>
    public DbSet<CheckoutSyncTask> CheckoutSyncTasks => Set<CheckoutSyncTask>();

    /// <summary>Gets idempotent tracking records for active session pre-expiry notifications.</summary>
    public DbSet<SessionPreExpiryReminder> SessionPreExpiryReminders => Set<SessionPreExpiryReminder>();

    /// <summary>Gets wrong-slot parking violation and relocation records.</summary>
    public DbSet<SlotViolationRecord> SlotViolationRecords => Set<SlotViolationRecord>();

    /// <summary>
    /// Configures global conventions for entity properties.
    /// </summary>
    /// <param name="configurationBuilder">The model configuration builder.</param>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // All times are stored in UTC; mark values read back as UTC so the API always returns "...Z"
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>Configures the persistence model.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new AuditLogConfiguration());
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SessionDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
