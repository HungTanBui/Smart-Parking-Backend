using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class ParkingZoneConfiguration : IEntityTypeConfiguration<ParkingZone>
{
    public void Configure(EntityTypeBuilder<ParkingZone> builder)
    {
        builder.ToTable("ParkingZones");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ZoneCode)
            .IsRequired()
            .HasMaxLength(10);

        builder.Property(x => x.ZoneName)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(x => x.Description)
            .HasMaxLength(255);

        builder.Property(x => x.IsPenaltyZone)
            .IsRequired()
            .HasDefaultValue(false);

        // Soft delete: deleted zones are hidden from every query (IgnoreQueryFilters to see them)
        builder.HasQueryFilter(x => x.IsActive);

        // Ensures zone letter (A -> X) is unique among the lot's active zones
        builder.HasIndex(x => new { x.ParkingLotId, x.ZoneCode })
            .IsUnique()
            .HasFilter("[IsActive] = 1");

        builder.HasMany(x => x.Slots)
            .WithOne(x => x.Zone)
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
