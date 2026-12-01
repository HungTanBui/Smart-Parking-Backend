using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Persistence.Configurations;

/// <summary>
/// Entity Framework Core mapping configuration for <see cref="Reservation"/>.
/// </summary>
public class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    /// <summary>
    /// Configures the Reservation entity mapping.
    /// </summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("Reservations");

        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.Status, x.StartTime, x.Id });

        builder.Property(x => x.ReservationCode)
            .IsRequired()
            .HasMaxLength(30);

        builder.HasIndex(x => x.ReservationCode)
            .IsUnique()
            .HasDatabaseName("IX_Reservations_ReservationCode");

        builder.Property(x => x.ParkingLotId)
            .IsRequired();

        builder.Property(x => x.ParkingLotName)
            .HasMaxLength(200);

        builder.Property(x => x.FloorId)
            .IsRequired();

        builder.Property(x => x.ZoneId)
            .IsRequired();

        builder.Property(x => x.SlotId)
            .IsRequired();

        builder.Property(x => x.SlotCode)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.UserId)
            .IsRequired();

        builder.Property(x => x.PlateNumber)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property<string>("NormalizedPlateNumber")
            .HasMaxLength(20)
            .HasComputedColumnSql("REPLACE(REPLACE(REPLACE(UPPER([PlateNumber]), '-', ''), '.', ''), ' ', '')", stored: true);

        builder.Property(x => x.VehicleType)
            .IsRequired()
            .HasMaxLength(20)
            .HasDefaultValue("car4");

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.TotalAmount)
            .IsRequired();

        builder.Property(x => x.OriginalAmount)
            .IsRequired(false);

        builder.Property(x => x.BaseAmount)
            .IsRequired(false);

        builder.Property(x => x.OvernightAmount)
            .IsRequired(false);

        builder.Property(x => x.VoucherCode)
            .HasMaxLength(40);

        builder.Property(x => x.DiscountAmount)
            .IsRequired(false);

        // NULL marks a booking made before time-segmented peak pricing (old rule at check-out), so no default value
        builder.Property(x => x.PeakSurchargeVnd)
            .IsRequired(false);

        builder.Property(x => x.PeakMinutes)
            .IsRequired(false);

        builder.Ignore(x => x.IsSegmentedPriced);

        builder.Property(x => x.BookingType)
            .IsRequired()
            .HasConversion<byte>()
            .HasDefaultValue(BookingType.Hourly);

        builder.Property(x => x.StartTime)
            .IsRequired();

        builder.Property(x => x.EndTime)
            .IsRequired();

        builder.Property(x => x.HoldExpiresAt)
            .IsRequired();

        builder.Property(x => x.FailureReason)
            .HasMaxLength(500);

        builder.Property(x => x.ConfirmedPaymentTransactionId);

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        // Optimized indexes for frequent lookups and background workers
        builder.HasIndex(x => new { x.HoldExpiresAt, x.Status })
            .HasDatabaseName("IX_Reservations_HoldExpiresAt_Status");

        builder.HasIndex(x => new { x.UserId, x.Status })
            .HasDatabaseName("IX_Reservations_UserId_Status");

        // One Pending reservation per user even when two requests race past the handler's check (B-02).
        // Status is stored as a byte: 0 = Pending.
        builder.HasIndex(x => x.UserId)
            .IsUnique()
            .HasFilter("[Status] = 0")
            .HasDatabaseName("UX_Reservations_User_Pending");

        builder.HasIndex(x => new { x.SlotId, x.Status })
            .HasDatabaseName("IX_Reservations_SlotId_Status");

        builder.HasIndex(x => new { x.ParkingLotId, x.Status })
            .HasDatabaseName("IX_Reservations_ParkingLotId_Status");

        builder.HasIndex(x => new { x.PlateNumber, x.Status })
            .HasDatabaseName("IX_Reservations_PlateNumber_Status");

        builder.HasIndex("NormalizedPlateNumber", nameof(Reservation.Status))
            .HasDatabaseName("IX_Reservations_NormalizedPlateNumber_Status");

        builder.HasIndex(nameof(Reservation.ParkingLotId), "NormalizedPlateNumber", nameof(Reservation.Status))
            .HasDatabaseName("IX_Reservations_ParkingLotId_NormalizedPlateNumber_Status");

        builder.HasIndex(x => x.ConfirmedPaymentTransactionId)
            .HasDatabaseName("IX_Reservations_ConfirmedPaymentTransactionId");
    }
}
