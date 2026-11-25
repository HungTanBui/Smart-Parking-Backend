using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Persistence.Configurations;

/// <summary>Maps <see cref="ShiftReplacementLog"/>.</summary>
public class ShiftReplacementLogConfiguration : IEntityTypeConfiguration<ShiftReplacementLog>
{
    /// <summary>Configures persistence for immutable shift replacement audit logs.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<ShiftReplacementLog> builder)
    {
        builder.ToTable("ShiftReplacementLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Reason).HasMaxLength(ShiftReplacementLog.ReasonMaxLength).IsRequired();
        builder.Property(x => x.ChangedBy).IsRequired();
        builder.Property(x => x.ChangedAt).IsRequired();

        builder.HasIndex(x => new { x.AssignmentId, x.ChangedAt });
        builder.HasIndex(x => new { x.ParkingLotId, x.ChangedAt });
    }
}
