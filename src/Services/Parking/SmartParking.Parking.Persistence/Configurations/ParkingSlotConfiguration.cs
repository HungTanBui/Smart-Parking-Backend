using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

/// <summary>Maps ParkingSlot storage and indexes.</summary>
public class ParkingSlotConfiguration : IEntityTypeConfiguration<ParkingSlot>
{
    /// <summary>Configures the ParkingSlot table and its indexes.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<ParkingSlot> builder)
    {
        builder.ToTable("ParkingSlots");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.SlotCode)
            .IsRequired()
            .HasMaxLength(20);

        // Slot code is unique within a lot (OR-LOT-02), deleted slots included: codes are never reused
        builder.HasIndex(x => new { x.ParkingLotId, x.SlotCode })
            .IsUnique()
            .HasDatabaseName("IX_ParkingSlots_ParkingLotId_SlotCode");

        // Soft delete: deleted slots are hidden from every query (IgnoreQueryFilters to see them)
        builder.HasQueryFilter(x => x.IsActive);
        builder.HasIndex(x => x.SlotCode).HasFilter("[IsActive] = 1");
        builder.HasIndex(x => new { x.ReservedUntil, x.Id })
            .HasFilter("[IsActive] = 1 AND [Status] = 1");

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.PendingStatus)
            .HasConversion<byte?>();

        builder.Property(x => x.SlotType)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.IsPenaltySlot)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(x => x.Orientation)
            .HasMaxLength(15)
            .HasDefaultValue("vertical");

        builder.Property(x => x.Width)
            .HasDefaultValue(2.5f);

        builder.Property(x => x.Height)
            .HasDefaultValue(5.0f);

        builder.Property(x => x.CurrentPlateNumber)
            .HasMaxLength(20);

        builder.Property(x => x.ReservedByReservationId);

        // Optimistic concurrency token
        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        // Optimized composite indexes for real-time SignalR queries
        builder.HasIndex(x => new { x.FloorId, x.Status })
            .HasDatabaseName("IX_ParkingSlots_FloorId_Status");

        builder.HasIndex(x => new { x.ParkingLotId, x.Status })
            .HasDatabaseName("IX_ParkingSlots_ParkingLotId_Status");

        builder.HasIndex(x => x.ZoneId)
            .HasDatabaseName("IX_ParkingSlots_ZoneId");

        builder.HasIndex(x => x.ReservedByReservationId)
            .HasDatabaseName("IX_ParkingSlots_ReservedByReservationId");

        builder.HasMany(x => x.StatusHistories)
            .WithOne(x => x.Slot)
            .HasForeignKey(x => x.SlotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
