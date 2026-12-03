using Microsoft.EntityFrameworkCore;
using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Infrastructure.Persistence.Context;

public class VehicleDbContext : DbContext
{
    public DbSet<Domain.Entities.Vehicle> Vehicles => Set<Domain.Entities.Vehicle>();
    public DbSet<VehicleRegistrationCertificate> Certificates => Set<VehicleRegistrationCertificate>();
    public DbSet<VehicleShare> VehicleShares => Set<VehicleShare>();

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
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(VehicleDbContext).Assembly);
    }
}
