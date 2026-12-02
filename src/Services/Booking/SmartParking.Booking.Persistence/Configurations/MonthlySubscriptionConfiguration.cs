using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Booking.Domain.Entities;

namespace SmartParking.Booking.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for <see cref="MonthlySubscription"/>.
/// </summary>
public class MonthlySubscriptionConfiguration : IEntityTypeConfiguration<MonthlySubscription>
{
    /// <summary>
    /// Configures the MonthlySubscription entity mapping.
    /// </summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<MonthlySubscription> builder)
    {
        builder.ToTable("MonthlySubscriptions");

        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.Status, x.EndDate, x.Id });

        builder.Property(x => x.SubscriptionCode)
            .IsRequired()
            .HasMaxLength(30);

        builder.HasIndex(x => x.SubscriptionCode)
            .IsUnique()
            .HasDatabaseName("IX_MonthlySubscriptions_SubscriptionCode");

        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.ParkingLotId).IsRequired();
        builder.Property(x => x.ParkingLotName).HasMaxLength(200);

        builder.Property(x => x.PlanType)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.SlotCode).HasMaxLength(20);

        builder.Property(x => x.PlateNumber)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.VehicleType)
            .IsRequired()
            .HasMaxLength(20)
            .HasDefaultValue("car4");

        builder.Property(x => x.StartDate).IsRequired();
        builder.Property(x => x.EndDate).IsRequired();
        builder.Property(x => x.TotalMonths).IsRequired();
        builder.Property(x => x.MonthlyFee).IsRequired();
        builder.Property(x => x.TotalAmount).IsRequired();

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.HoldExpiresAt).IsRequired();
        builder.Property(x => x.FailureReason).HasMaxLength(500);
        builder.Property(x => x.LastExpiryReminderPeriodEndUtc);
        builder.Property(x => x.LastExpiryReminderDays);
        builder.Property(x => x.LastExpiryReminderSentAtUtc);
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasMany(x => x.Orders)
            .WithOne(o => o.MonthlySubscription)
            .HasForeignKey(o => o.MonthlySubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.UserId, x.Status })
            .HasDatabaseName("IX_MonthlySubscriptions_UserId_Status");

        builder.HasIndex(x => new { x.ParkingLotId, x.Status, x.PlanType })
            .HasDatabaseName("IX_MonthlySubscriptions_Lot_Status_Plan");

        builder.HasIndex(x => new { x.SlotId, x.Status })
            .HasDatabaseName("IX_MonthlySubscriptions_SlotId_Status");

        builder.HasIndex(x => new { x.PlateNumber, x.ParkingLotId, x.Status })
            .HasDatabaseName("IX_MonthlySubscriptions_Plate_Lot_Status");

        builder.HasIndex(x => new { x.Status, x.EndDate })
            .HasDatabaseName("IX_MonthlySubscriptions_Status_EndDate");
    }
}
