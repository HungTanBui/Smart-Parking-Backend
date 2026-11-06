using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class AttendanceCorrectionConfiguration : IEntityTypeConfiguration<AttendanceCorrection>
{
    /// <summary>Configures persistence for attendance correction requests.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<AttendanceCorrection> builder)
    {
        builder.ToTable("AttendanceCorrections");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReviewNote).HasMaxLength(500);
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasIndex(x => new { x.ParkingLotId, x.Status });
        builder.HasIndex(x => x.ShiftAssignmentId)
            .IsUnique()
            .HasFilter("[Status] = N'Pending'")
            .HasDatabaseName("UX_AttendanceCorrections_Assignment_Pending");
        builder.HasOne(x => x.ShiftAssignment)
            .WithMany()
            .HasForeignKey(x => x.ShiftAssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
