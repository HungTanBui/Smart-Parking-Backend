using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartParking.Vehicle.Persistence.Configurations;

public class VehicleConfiguration : IEntityTypeConfiguration<Domain.Entities.Vehicle>
{
    /// <summary>Configures vehicle persistence and guards concurrent plate and payment consent updates.</summary>
    /// <param name="entity">Vehicle entity mapping builder.</param>
    public void Configure(EntityTypeBuilder<Domain.Entities.Vehicle> entity)
    {
        entity.ToTable("Vehicles");

        entity.HasKey(v => v.Id);

        entity.Property(v => v.VehicleCode)
            .HasMaxLength(50)
            .IsRequired();

        entity.Property(v => v.UserId)
            .IsRequired();

        entity.Property(v => v.LicensePlate)
            .HasMaxLength(30)
            .IsRequired();

        entity.Property(v => v.NormalizedLicensePlate)
            .IsConcurrencyToken()
            .HasMaxLength(30)
            .IsRequired();

        entity.Property(v => v.EngineType)
            .HasMaxLength(30)
            .IsRequired();

        entity.Property(v => v.VehicleBrand)
            .HasMaxLength(50);

        entity.Property(v => v.VehicleModel)
            .HasMaxLength(50);

        entity.Property(v => v.CustomName)
            .HasMaxLength(100);

        entity.Property(v => v.VehicleColor)
            .HasMaxLength(50);

        entity.Property(v => v.VehicleType)
            .HasConversion<int>()
            .IsRequired();

        entity.Property(v => v.AutoPayment)
            .IsConcurrencyToken()
            .HasDefaultValue(false);

        entity.Property(v => v.IsActive)
            .HasDefaultValue(true);

        entity.Property(v => v.CreatedAt)
            .IsRequired();

        // Private storage object path (never exposed by the API)
        entity.Property(v => v.ImageObjectPath)
            .HasMaxLength(500);

        entity.Ignore(v => v.HasImage);

        // Indexes
        entity.HasIndex(v => v.UserId);

        // VehicleCode is derived from the plate: unique among active vehicles, like the plate
        entity.HasIndex(v => v.VehicleCode)
            .IsUnique()
            .HasFilter("[IsActive] = 1");

        // Filtered Unique Index: License plate must be unique among active vehicles
        entity.HasIndex(v => v.NormalizedLicensePlate)
            .IsUnique()
            .HasFilter("[IsActive] = 1");

        // Relationship
        entity.HasMany(v => v.Certificates)
            .WithOne(c => c.Vehicle)
            .HasForeignKey(c => c.VehicleId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.HasMany(v => v.Shares)
            .WithOne(s => s.Vehicle)
            .HasForeignKey(s => s.VehicleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
