using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Persistence.Configurations;

/// <summary>Configures persistence for <see cref="SessionPreExpiryReminder"/>.</summary>
public class SessionPreExpiryReminderConfiguration : IEntityTypeConfiguration<SessionPreExpiryReminder>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SessionPreExpiryReminder> builder)
    {
        builder.ToTable("SessionPreExpiryReminders");

        builder.HasKey(x => x.SessionId);

        builder.Property(x => x.LastBookedEndTimeUtc).IsRequired();
        builder.Property(x => x.LastWarningMinutes).IsRequired();
        builder.Property(x => x.SentAtUtc).IsRequired();

        builder.HasOne<ParkingSession>()
            .WithOne()
            .HasForeignKey<SessionPreExpiryReminder>(x => x.SessionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
