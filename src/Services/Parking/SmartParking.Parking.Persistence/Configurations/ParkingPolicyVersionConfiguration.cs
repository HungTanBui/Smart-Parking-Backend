using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Seed;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

/// <summary>Table ParkingPolicyVersions: per-lot policy versions plus the seeded SPACEIN default (ParkingLotId null).</summary>
public class ParkingPolicyVersionConfiguration : IEntityTypeConfiguration<ParkingPolicyVersion>
{
    /// <summary>
    /// Configures columns, indexes, the lot relationship and the default policy seed row.
    /// </summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<ParkingPolicyVersion> builder)
    {
        builder.ToTable("ParkingPolicyVersions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ClausesJson).IsRequired();
        builder.Property(x => x.ContentHash).HasMaxLength(64).IsFixedLength().IsUnicode(false).IsRequired();
        // Concurrency token: an UPDATE or DELETE built from a stale read (e.g. saving a draft that another request
        // has just published) matches no row instead of overwriting or deleting the published evidence.
        builder.Property(x => x.Status).HasConversion<byte>().IsConcurrencyToken();

        // At most one Draft and one Published row per lot. The filter is explicit so that the default policy
        // (ParkingLotId NULL) is covered too: SQL Server unique indexes treat NULLs as equal.
        builder.HasIndex(x => new { x.ParkingLotId, x.Status })
            .IsUnique()
            .HasFilter($"[Status] IN ({(byte)ParkingPolicyStatus.Draft}, {(byte)ParkingPolicyStatus.Published})")
            .HasDatabaseName("IX_ParkingPolicyVersions_ParkingLotId_Status_Current");

        // Version numbers never repeat within a lot (the default policy included, hence no NOT NULL filter)
        builder.HasIndex(x => new { x.ParkingLotId, x.VersionNumber })
            .IsUnique()
            .HasFilter(null);

        // Lots are only hard-deleted by the seeder (untouched demo lots); their policies go with them.
        // Kept as cascade because ParkingDataSeeder belongs to another team member; acceptances are restricted
        // (see ParkingPolicyAcceptanceConfiguration), so a lot whose policy has acceptances cannot be deleted.
        builder.HasOne(x => x.ParkingLot)
            .WithMany()
            .HasForeignKey(x => x.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);

        var clausesJson = ParkingPolicyVersion.SerializeClauses(DefaultParkingPolicySeed.Clauses);
        builder.HasData(new
        {
            DefaultParkingPolicySeed.Id,
            ParkingLotId = (Guid?)null,
            VersionNumber = 1,
            DefaultParkingPolicySeed.Title,
            ClausesJson = clausesJson,
            ContentHash = ParkingPolicyVersion.ComputeContentHash(DefaultParkingPolicySeed.Title, clausesJson),
            Status = ParkingPolicyStatus.Published,
            PublishedAtUtc = (DateTime?)DefaultParkingPolicySeed.PublishedAtUtc,
            PublishedBy = (Guid?)null,
            CreatedAtUtc = DefaultParkingPolicySeed.PublishedAtUtc,
            UpdatedAtUtc = DefaultParkingPolicySeed.PublishedAtUtc
        });
    }
}
