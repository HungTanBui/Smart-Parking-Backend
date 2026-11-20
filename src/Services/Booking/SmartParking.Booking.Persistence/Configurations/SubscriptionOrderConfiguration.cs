using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Booking.Domain.Entities;

namespace SmartParking.Booking.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for <see cref="SubscriptionOrder"/>.
/// </summary>
public class SubscriptionOrderConfiguration : IEntityTypeConfiguration<SubscriptionOrder>
{
    /// <summary>
    /// Configures the SubscriptionOrder entity mapping.
    /// </summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<SubscriptionOrder> builder)
    {
        builder.ToTable("SubscriptionOrders");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.OrderCode)
            .IsRequired()
            .HasMaxLength(30);

        builder.HasIndex(x => x.OrderCode)
            .IsUnique()
            .HasDatabaseName("IX_SubscriptionOrders_OrderCode");

        builder.Property(x => x.MonthlySubscriptionId).IsRequired();
        builder.Property(x => x.UserId).IsRequired();

        builder.Property(x => x.OrderType)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.Months).IsRequired();
        builder.Property(x => x.UnitMonthlyFee).IsRequired();
        builder.Property(x => x.Amount).IsRequired();
        builder.Property(x => x.NewEndDate).IsRequired();

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.HoldExpiresAt).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.UserId, x.Status })
            .HasDatabaseName("IX_SubscriptionOrders_UserId_Status");

        builder.HasIndex(x => new { x.HoldExpiresAt, x.Status })
            .HasDatabaseName("IX_SubscriptionOrders_HoldExpiresAt_Status");
    }
}
