using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class AttendanceConfiguration : IEntityTypeConfiguration<Attendance>
{
    /// <summary>Configures persistence for attendance evidence and review state.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<Attendance> builder)
    {
        builder.ToTable("Attendances");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ClockInLatitude).HasPrecision(9, 6);
        builder.Property(x => x.ClockInLongitude).HasPrecision(9, 6);
        builder.Property(x => x.ClockOutLatitude).HasPrecision(9, 6);
        builder.Property(x => x.ClockOutLongitude).HasPrecision(9, 6);
        builder.Property(x => x.ClockInFace).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ClockOutFace).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReviewStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReviewNote).HasMaxLength(500);
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasIndex(x => x.ShiftAssignmentId).IsUnique();
        builder.HasIndex(x => new { x.ParkingLotId, x.ReviewStatus });
        builder.HasOne(x => x.ShiftAssignment)
            .WithOne()
            .HasForeignKey<Attendance>(x => x.ShiftAssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
