using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class LotPricingPolicyConfiguration : IEntityTypeConfiguration<LotPricingPolicy>
{
    /// <summary>
    /// Maps tariff versions: unique version per lot, effective-time index, multiplier precision and the weekly peak
    /// schedule stored as JSON.
    /// </summary>
    /// <param name="builder">Entity builder.</param>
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

        builder.Property(x => x.MaxDynamicMultiplier).HasPrecision(3, 2);
        builder.Property(x => x.PeakMultiplier).HasPrecision(3, 2);
        builder.Property(x => x.OccupancyMultiplier).HasPrecision(3, 2);

        // Weekly peak schedule (null = version saved before it existed)
        builder.Property(x => x.PeakWindows)
            .HasColumnName("PeakWindowsJson")
            .HasConversion(PeakWindowsJsonConverter.Converter, PeakWindowsJsonConverter.Comparer)
            .IsRequired(false);

        // Lots are never hard-deleted by the API (only the seeder rebuilds an untouched seed lot)
        builder.HasOne(x => x.ParkingLot)
            .WithMany()
            .HasForeignKey(x => x.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
