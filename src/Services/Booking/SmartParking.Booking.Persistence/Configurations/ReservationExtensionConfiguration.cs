using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Booking.Domain.Entities;

namespace SmartParking.Booking.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for <see cref="ReservationExtension"/>.
/// </summary>
public class ReservationExtensionConfiguration : IEntityTypeConfiguration<ReservationExtension>
{
    /// <summary>
    /// Configures the ReservationExtension entity mapping.
    /// </summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<ReservationExtension> builder)
    {
        builder.ToTable("ReservationExtensions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ReservationId)
            .IsRequired();

        builder.Property(x => x.UserId)
            .IsRequired();

        builder.Property(x => x.OldEndTime)
            .IsRequired();

        builder.Property(x => x.NewEndTime)
            .IsRequired();

        builder.Property(x => x.AmountVnd)
            .IsRequired();

        builder.Property(x => x.PayNow)
            .IsRequired();

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.Property(x => x.PaidAt)
            .IsRequired(false);

        builder.Property(x => x.PaymentTransactionId)
            .IsRequired(false);

        builder.HasOne(x => x.Reservation)
            .WithMany()
            .HasForeignKey(x => x.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.ReservationId, x.Status })
            .HasDatabaseName("IX_ReservationExtensions_ReservationId_Status");

        builder.HasIndex(x => x.UserId)
            .HasDatabaseName("IX_ReservationExtensions_UserId");

        // Enforce at most one AwaitingPayment extension per reservation even under concurrent requests.
        // Status is stored as byte: 1 = AwaitingPayment.
        builder.HasIndex(x => x.ReservationId)
            .IsUnique()
            .HasFilter("[Status] = 1")
            .HasDatabaseName("UX_ReservationExtensions_Reservation_AwaitingPayment");
    }
}
