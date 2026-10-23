using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class LotPricingPolicyConfiguration : IEntityTypeConfiguration<LotPricingPolicy>
{
    public void Configure(EntityTypeBuilder<LotPricingPolicy> builder)
    {
        builder.ToTable("LotPricingPolicies");

        builder.HasKey(x => x.Id);

        // One row per version and lot; versions are only appended
        builder.HasIndex(x => new { x.ParkingLotId, x.Version })
            .IsUnique();

        // "Effective at T" lookups
        builder.HasIndex(x => new { x.ParkingLotId, x.EffectiveFrom })
            .HasDatabaseName("IX_LotPricingPolicies_ParkingLotId_EffectiveFrom");

        builder.Property(x => x.HourlyMotorbikePrice).HasDefaultValue(5000L);
        builder.Property(x => x.OvernightMotorbikeFee).HasDefaultValue(25000L);
        builder.Property(x => x.MaxDynamicMultiplier).HasPrecision(3, 2);

        // Lots are never hard-deleted by the API (only the seeder rebuilds an untouched seed lot)
        builder.HasOne(x => x.ParkingLot)
            .WithMany()
            .HasForeignKey(x => x.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
