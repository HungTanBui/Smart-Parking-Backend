using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class SlotStatusHistoryConfiguration : IEntityTypeConfiguration<SlotStatusHistory>
{
    public void Configure(EntityTypeBuilder<SlotStatusHistory> builder)
    {
        builder.ToTable("SlotStatusHistories");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.OldStatus)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.NewStatus)
            .IsRequired()
            .HasConversion<byte>();

        builder.Property(x => x.ChangedReason)
            .HasMaxLength(255);

        builder.Property(x => x.TriggeredBy)
            .HasMaxLength(100);

        builder.Property(x => x.PlateNumber)
            .HasMaxLength(20);

        builder.HasIndex(x => new { x.SlotId, x.ChangedAt })
            .HasDatabaseName("IX_SlotStatusHistories_SlotId_ChangedAt");
    }
}
