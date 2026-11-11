using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class ShiftAssignmentConfiguration : IEntityTypeConfiguration<ShiftAssignment>
{
    /// <summary>Configures persistence for shift assignment snapshots.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<ShiftAssignment> builder)
    {
        builder.ToTable("ShiftAssignments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.PositionId).IsRequired();
        builder.Property(x => x.PositionName).HasMaxLength(LotPosition.NameMaxLength).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.Property(x => x.StartsAt).IsRequired();
        builder.Property(x => x.EndsAt).IsRequired();
        builder.Property(x => x.BreakMinutes).IsRequired();
        builder.Property(x => x.BreakStartsAt);
        builder.Property(x => x.AssignedBy).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasIndex(x => new { x.StaffUserId, x.StartsAt });
        builder.HasIndex(x => new { x.ParkingLotId, x.WorkDate });
        builder.HasIndex(x => x.PositionId);
        builder.HasOne<LotPosition>()
            .WithMany()
            .HasForeignKey(x => x.PositionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Shift)
            .WithMany()
            .HasForeignKey(x => x.ShiftId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
