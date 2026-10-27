using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class StaffAssignmentConfiguration : IEntityTypeConfiguration<StaffAssignment>
{
    public void Configure(EntityTypeBuilder<StaffAssignment> builder)
    {
        builder.ToTable("StaffAssignments");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.StaffUserId)
            .IsRequired();

        builder.Property(x => x.ParkingLotId)
            .IsRequired();

        builder.Property(x => x.AssignedFrom)
            .IsRequired();

        builder.Property(x => x.AssignedTo);

        builder.Property(x => x.IsActive)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(x => x.AssignedBy);

        builder.Property(x => x.Note)
            .HasMaxLength(500);

        builder.HasIndex(x => new { x.StaffUserId, x.IsActive })
            .HasDatabaseName("IX_StaffAssignments_StaffUserId_IsActive");

        builder.HasIndex(x => new { x.ParkingLotId, x.IsActive })
            .HasDatabaseName("IX_StaffAssignments_ParkingLotId_IsActive");

        builder.HasOne(x => x.ParkingLot)
            .WithMany()
            .HasForeignKey(x => x.ParkingLotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
