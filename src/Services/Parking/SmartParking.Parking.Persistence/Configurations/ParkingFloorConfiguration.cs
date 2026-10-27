using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class ParkingFloorConfiguration : IEntityTypeConfiguration<ParkingFloor>
{
    public void Configure(EntityTypeBuilder<ParkingFloor> builder)
    {
        builder.ToTable("ParkingFloors");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.ShortName)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.SlotPrefix)
            .IsRequired()
            .HasMaxLength(10);

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.StatusReason)
            .HasMaxLength(500);

        // Soft delete: deleted floors are hidden from every query (IgnoreQueryFilters to see them)
        builder.HasQueryFilter(x => x.IsActive);

        // Floor number is unique among the lot's active floors
        builder.HasIndex(x => new { x.ParkingLotId, x.FloorNumber })
            .IsUnique()
            .HasFilter("[IsActive] = 1");

        builder.HasMany(x => x.Zones)
            .WithOne(x => x.Floor)
            .HasForeignKey(x => x.FloorId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Slots)
            .WithOne(x => x.Floor)
            .HasForeignKey(x => x.FloorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
