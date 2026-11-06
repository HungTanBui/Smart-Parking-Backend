using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class AttendanceChangeLogConfiguration : IEntityTypeConfiguration<AttendanceChangeLog>
{
    /// <summary>Configures persistence for immutable attendance change history.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<AttendanceChangeLog> builder)
    {
        builder.ToTable("AttendanceChangeLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        builder.Property(x => x.Source).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.ChangedAt).IsRequired();

        builder.HasIndex(x => new { x.ShiftAssignmentId, x.ChangedAt });
        builder.HasOne(x => x.ShiftAssignment)
            .WithMany()
            .HasForeignKey(x => x.ShiftAssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
