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

        builder.Property(x => x.Latitude)
            .IsRequired(false);

        builder.Property(x => x.Longitude)
            .IsRequired(false);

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
