using MassTransit;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Shared.Infrastructure.Auditing;

namespace SmartParking.Booking.Persistence.Context;

/// <summary>
/// Database context for the SmartParking Booking microservice.
/// </summary>
public class BookingDbContext : DbContext
{
    /// <summary>
    /// Initializes a new instance of <see cref="BookingDbContext"/>.
    /// </summary>
    /// <param name="options">DbContext options.</param>
    public BookingDbContext(DbContextOptions<BookingDbContext> options) : base(options)
    {
    }

    /// <summary>
    /// Gets the Reservations DbSet.
    /// </summary>
    public DbSet<Reservation> Reservations => Set<Reservation>();

    /// <summary>
    /// Gets the ReservationExtensions DbSet.
    /// </summary>
    public DbSet<ReservationExtension> ReservationExtensions => Set<ReservationExtension>();

    /// <summary>
    /// Gets the MonthlySubscriptions DbSet.
    /// </summary>
    public DbSet<MonthlySubscription> MonthlySubscriptions => Set<MonthlySubscription>();

    /// <summary>
    /// Gets the SubscriptionOrders DbSet.
    /// </summary>
    public DbSet<SubscriptionOrder> SubscriptionOrders => Set<SubscriptionOrder>();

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

    /// <summary>
    /// Applies entity configurations from current assembly.
    /// </summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookingDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new AuditLogConfiguration());
        base.OnModelCreating(modelBuilder);

        // MassTransit EF outbox/inbox: refund requests leave with the state change they describe; redeliveries are skipped.
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}
