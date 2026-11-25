using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Persistence.Context;

public class SessionDbContext : DbContext
{
    public SessionDbContext(DbContextOptions<SessionDbContext> options) : base(options)
    {
    }

    public DbSet<ParkingSession> ParkingSessions => Set<ParkingSession>();

    /// <summary>Gets the outbox table storing pending check-out synchronization tasks.</summary>
    public DbSet<CheckoutSyncTask> CheckoutSyncTasks => Set<CheckoutSyncTask>();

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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SessionDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
