using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;

namespace SmartParking.Session.Persistence.Configurations;

/// <summary>EF Core configuration for <see cref="SlotViolationRecord"/>.</summary>
public class SlotViolationRecordConfiguration : IEntityTypeConfiguration<SlotViolationRecord>
{
    /// <summary>Configures the <c>SlotViolationRecords</c> table, constraints, and indexes.</summary>
    /// <param name="builder">Entity type builder.</param>
    public void Configure(EntityTypeBuilder<SlotViolationRecord> builder)
    {
        builder.ToTable("SlotViolationRecords");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.LicensePlate)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.NormalizedPlate)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.OriginalSlotCode)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(x => x.MisplacedSlotCode)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(x => x.TargetPenaltySlotCode)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(x => x.ReportedByStaffName)
            .HasMaxLength(150);

        builder.Property(x => x.RelocatedByStaffName)
            .HasMaxLength(150);

        builder.Property(x => x.Notes)
            .HasMaxLength(500);

        builder.Property(x => x.Type)
            .HasConversion<int>()
            .HasDefaultValue(ViolationType.WrongSlot)
            .HasSentinel((ViolationType)0)
            .IsRequired();

        builder.HasOne(x => x.Session)
            .WithMany()
            .HasForeignKey(x => x.SessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.ParkingLotId, x.Status, x.ReportedAtUtc });
        builder.HasIndex(x => x.SessionId);
    }
}
