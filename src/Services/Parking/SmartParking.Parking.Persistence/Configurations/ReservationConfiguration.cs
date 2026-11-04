using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

/// <summary>
/// Cấu hình Entity Framework Core cho thực thể <see cref="Reservation"/>.
/// </summary>
public class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("Reservations");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ReservationCode)
            .IsRequired()
            .HasMaxLength(30);

        builder.HasIndex(x => x.ReservationCode)
            .IsUnique()
            .HasDatabaseName("IX_Reservations_ReservationCode");

        builder.Property(x => x.SlotCode)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.PlateNumber)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.VehicleType)
            .IsRequired()
            .HasMaxLength(20)
            .HasDefaultValue("car4");

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.CancellationReason)
            .HasMaxLength(500);

        builder.Property(x => x.RefundStatus)
            .HasMaxLength(30);

        builder.Property(x => x.RefundAmount)
            .HasDefaultValue(0L);

        builder.Property(x => x.TotalAmount)
            .IsRequired();

        builder.Property(x => x.StartTime)
            .IsRequired();

        builder.Property(x => x.EndTime)
            .IsRequired();

        builder.Property(x => x.HoldExpiresAt)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        // Foreign keys
        builder.HasOne(x => x.ParkingLot)
            .WithMany()
            .HasForeignKey(x => x.ParkingLotId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Slot)
            .WithMany()
            .HasForeignKey(x => x.SlotId)
            .OnDelete(DeleteBehavior.Restrict);

        // Optimized indexes for frequent lookups and background worker
        builder.HasIndex(x => new { x.HoldExpiresAt, x.Status })
            .HasDatabaseName("IX_Reservations_HoldExpiresAt_Status");

        builder.HasIndex(x => new { x.UserId, x.Status })
            .HasDatabaseName("IX_Reservations_UserId_Status");

        builder.HasIndex(x => new { x.SlotId, x.Status })
            .HasDatabaseName("IX_Reservations_SlotId_Status");
    }
}

