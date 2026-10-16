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

        // Ensures zone letter (A -> X) is unique across the facility
        builder.HasIndex(x => new { x.ParkingLotId, x.ZoneCode })
            .IsUnique();

        builder.HasMany(x => x.Slots)
            .WithOne(x => x.Zone)
            .HasForeignKey(x => x.ZoneId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
