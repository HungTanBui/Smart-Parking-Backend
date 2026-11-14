using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Persistence.Configurations;

public class LotPositionConfiguration : IEntityTypeConfiguration<LotPosition>
{
    /// <summary>Configures persistence for per-lot duty positions.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<LotPosition> builder)
    {
        builder.ToTable("LotPositions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(LotPosition.NameMaxLength);
        builder.Property(x => x.SortOrder).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasIndex(x => new { x.ParkingLotId, x.Name }).IsUnique();
    }
}
