using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Infrastructure.Persistence.Sagas;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the booking payment saga state; the rowversion lets the EF saga repository use optimistic concurrency.
/// </summary>
public class BookingPaymentStateConfiguration : IEntityTypeConfiguration<BookingPaymentState>
{
    /// <summary>Configures persistence for the booking payment saga state.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<BookingPaymentState> builder)
    {
        builder.ToTable("BookingPaymentStates");
        builder.HasKey(x => x.CorrelationId);
        builder.Property(x => x.CorrelationId).ValueGeneratedNever();
        builder.Property(x => x.CurrentState).IsRequired().HasMaxLength(64);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.PaidAmount).HasPrecision(18, 2);
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.PaymentId);
        builder.HasIndex(x => x.CurrentState);
    }
}
