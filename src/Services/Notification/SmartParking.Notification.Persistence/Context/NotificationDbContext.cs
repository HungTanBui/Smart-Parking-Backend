using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SmartParking.Notification.Domain.Entities;

namespace SmartParking.Notification.Persistence.Context;

/// <summary>
/// Database context of the Notification service (SmartParking_Notification).
/// </summary>
public class NotificationDbContext : DbContext
{
    /// <summary>
    /// Creates the context.
    /// </summary>
    /// <param name="options">Context options.</param>
    public NotificationDbContext(DbContextOptions<NotificationDbContext> options) : base(options)
    {
    }

    /// <summary>Notifications.</summary>
    public DbSet<UserNotification> Notifications => Set<UserNotification>();

    /// <summary>Per-user channel choices.</summary>
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();

    /// <summary>Registered external push devices and browser subscriptions.</summary>
    public DbSet<UserPushDevice> UserPushDevices => Set<UserPushDevice>();

    /// <summary>
    /// Reads every DateTime back as UTC so the API serialises it with "Z".
    /// </summary>
    /// <param name="configurationBuilder">Convention builder.</param>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>
    /// Maps the entities.
    /// </summary>
    /// <param name="modelBuilder">Model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserNotification>(b =>
        {
            b.ToTable("Notifications");
            b.HasKey(x => x.Id);
            b.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.EmailStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.PushStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Body).HasMaxLength(1000).IsRequired();
            b.Property(x => x.LinkUrl).HasMaxLength(500);
            b.Property(x => x.ReferenceId).HasMaxLength(100);
            b.Property(x => x.DedupKey).HasMaxLength(200).IsRequired();
            b.HasIndex(x => new { x.UserId, x.DedupKey }).IsUnique();
            b.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt });
            b.HasIndex(x => new { x.UserId, x.CreatedAt, x.Id });
            b.HasIndex(x => x.CreatedAt);
            b.HasIndex(x => x.CreatedAt, "IX_Notifications_PendingEmail_CreatedAt")
                .HasFilter("[EmailStatus] = 'Pending'");
            b.HasIndex(x => x.CreatedAt, "IX_Notifications_PendingPush_CreatedAt")
                .HasFilter("[PushStatus] = 'Pending'");
        });

        modelBuilder.Entity<NotificationPreference>(b =>
        {
            b.ToTable("NotificationPreferences");
            b.HasKey(x => x.UserId);
            b.Property(x => x.UserId).ValueGeneratedNever();
        });

        modelBuilder.Entity<UserPushDevice>(b =>
        {
            b.ToTable("UserPushDevices");
            b.HasKey(x => x.Id);
            b.Property(x => x.Platform).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.EndpointOrToken).HasMaxLength(2048).IsRequired();
            b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            b.Property(x => x.P256dh).HasMaxLength(512);
            b.Property(x => x.Auth).HasMaxLength(512);
            b.Property(x => x.DeviceName).HasMaxLength(200);
            b.HasIndex(x => new { x.UserId, x.TokenHash }).IsUnique();
            b.HasIndex(x => new { x.UserId, x.IsActive });
        });
    }
}

/// <summary>
/// Marks DateTime values as UTC on read and write.
/// </summary>
public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    /// <summary>
    /// Creates the converter.
    /// </summary>
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}
