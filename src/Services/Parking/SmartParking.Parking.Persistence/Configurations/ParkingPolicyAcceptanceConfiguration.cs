using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

/// <summary>Table ParkingPolicyAcceptances: which customer accepted which policy version, and when.</summary>
public class ParkingPolicyAcceptanceConfiguration : IEntityTypeConfiguration<ParkingPolicyAcceptance>
{
    /// <summary>
    /// Configures the key, the one-acceptance-per-version rule and the version relationship.
    /// </summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<ParkingPolicyAcceptance> builder)
    {
        builder.ToTable("ParkingPolicyAcceptances");

        builder.HasKey(x => x.Id);

        // Accepting the same version twice keeps the first record (two parallel requests: one insert wins)
        builder.HasIndex(x => new { x.UserId, x.PolicyVersionId })
            .IsUnique();

        builder.HasIndex(x => x.PolicyVersionId);

        // Hash of the accepted content, copied from the version: evidence of the exact text the customer agreed to
        builder.Property(x => x.ContentHash).HasMaxLength(64).IsFixedLength().IsUnicode(false).IsRequired();

        // Restrict: an acceptance is evidence, deleting its version must fail instead of silently deleting it
        builder.HasOne(x => x.PolicyVersion)
            .WithMany()
            .HasForeignKey(x => x.PolicyVersionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
