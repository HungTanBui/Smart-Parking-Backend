using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class ParkingLotConfiguration : IEntityTypeConfiguration<ParkingLot>
{
    public void Configure(EntityTypeBuilder<ParkingLot> builder)
    {
        builder.ToTable("ParkingLots");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code)
            .IsRequired()
            .HasMaxLength(50);

        builder.HasIndex(x => x.Code)
            .IsUnique();

        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(x => x.Address)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(x => x.Description)
            .HasMaxLength(1000);

        // WGS84, 6 decimal places (~0.1 m)
        builder.Property(x => x.Latitude).HasPrecision(9, 6);
        builder.Property(x => x.Longitude).HasPrecision(9, 6);
        builder.Property(x => x.EntranceLatitude).HasPrecision(9, 6);
        builder.Property(x => x.EntranceLongitude).HasPrecision(9, 6);

        builder.Property(x => x.Status)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.StatusReason)
            .HasMaxLength(500);

        builder.Property(x => x.ContactPhone)
            .HasMaxLength(15)
            .IsUnicode(false);

        builder.Property(x => x.HeightLimitMeters).HasPrecision(3, 2);

        builder.Property(x => x.Amenities)
            .HasConversion<int>();

        builder.Property(x => x.SupportedVehicleTypes)
            .HasConversion<int>();

        // Public list: active lots filtered by status
        builder.HasIndex(x => new { x.IsActive, x.Status })
            .HasDatabaseName("IX_ParkingLots_IsActive_Status");

        // "My lots" of a manager
        builder.HasIndex(x => x.ManagerId)
            .HasDatabaseName("IX_ParkingLots_ManagerId");

        builder.HasMany(x => x.Floors)
            .WithOne(x => x.ParkingLot)
            .HasForeignKey(x => x.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Zones)
            .WithOne(x => x.ParkingLot)
            .HasForeignKey(x => x.ParkingLotId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Slots)
            .WithOne(x => x.ParkingLot)
            .HasForeignKey(x => x.ParkingLotId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
