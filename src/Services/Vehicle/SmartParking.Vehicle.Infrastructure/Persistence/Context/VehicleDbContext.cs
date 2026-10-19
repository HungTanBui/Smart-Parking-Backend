using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Infrastructure.Persistence.Context;

public class VehicleDbContext : DbContext
{
    public DbSet<Domain.Entities.Vehicle> Vehicles => Set<Domain.Entities.Vehicle>();
    public DbSet<VehicleRegistrationCertificate> Certificates => Set<VehicleRegistrationCertificate>();

    public VehicleDbContext(DbContextOptions<VehicleDbContext> options) : base(options)
    {
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // All times are stored in UTC; mark values read back as UTC so the API always returns "...Z"
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Domain.Entities.Vehicle>(entity =>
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
        });

        modelBuilder.Entity<VehicleRegistrationCertificate>(entity =>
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
        });
    }
}
