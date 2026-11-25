using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Vehicle.Domain.Entities;

namespace SmartParking.Vehicle.Persistence.Configurations;

/// <summary>
/// Entity Framework Core configuration for <see cref="VehicleShare"/>.
/// </summary>
public class VehicleShareConfiguration : IEntityTypeConfiguration<VehicleShare>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<VehicleShare> entity)
    {
        entity.ToTable("VehicleShares");

        entity.HasKey(s => s.Id);

        entity.Property(s => s.VehicleId)
            .IsRequired();

        entity.Property(s => s.OwnerUserId)
            .IsRequired();

        entity.Property(s => s.SharedWithUserId)
            .IsRequired();

        entity.Property(s => s.RecipientEmail)
            .HasMaxLength(256)
            .IsRequired();

        entity.Property(s => s.RecipientName)
            .HasMaxLength(100);

        entity.Property(s => s.Status)
            .HasConversion<int>()
            .IsRequired();

        entity.Property(s => s.CreatedAt)
            .IsRequired();

        // Indexes for performance
        entity.HasIndex(s => s.VehicleId);
        entity.HasIndex(s => s.SharedWithUserId);
        entity.HasIndex(s => s.RecipientEmail);

        // Filtered unique index: a vehicle can only have one active share per recipient email
        entity.HasIndex(s => new { s.VehicleId, s.RecipientEmail })
            .IsUnique()
            .HasFilter("[Status] = 1");

        // Relationship: Cascade delete when the parent vehicle is permanently removed
        entity.HasOne(s => s.Vehicle)
            .WithMany(v => v.Shares)
            .HasForeignKey(s => s.VehicleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

