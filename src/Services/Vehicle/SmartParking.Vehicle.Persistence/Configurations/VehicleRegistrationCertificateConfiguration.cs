using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Persistence.Configurations;

public class VehicleRegistrationCertificateConfiguration : IEntityTypeConfiguration<VehicleRegistrationCertificate>
{
    public void Configure(EntityTypeBuilder<VehicleRegistrationCertificate> entity)
    {
        entity.ToTable("VehicleRegistrationCertificates");

        entity.HasKey(c => c.Id);

        entity.Property(c => c.UserId)
            .IsRequired();

        entity.Property(c => c.LicensePlate)
            .HasMaxLength(30);

        entity.Property(c => c.VehicleBrand)
            .HasMaxLength(50);

        entity.Property(c => c.VehicleModel)
            .HasMaxLength(50);

        entity.Property(c => c.VehicleColor)
            .HasMaxLength(50);

        entity.Property(c => c.EngineNumber)
            .HasMaxLength(50);

        entity.Property(c => c.ChassisNumber)
            .HasMaxLength(50);

        entity.Property(c => c.ImageUrl)
            .HasMaxLength(500);

        entity.Property(c => c.UploadedAt)
            .IsRequired();

        entity.HasIndex(c => c.UserId);
    }
}
