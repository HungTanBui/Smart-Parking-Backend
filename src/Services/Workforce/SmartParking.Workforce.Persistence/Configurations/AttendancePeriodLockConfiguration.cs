using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Persistence.Configurations;

public class AttendancePeriodLockConfiguration : IEntityTypeConfiguration<AttendancePeriodLock>
{
    /// <summary>Configures persistence for attendance period locks.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<AttendancePeriodLock> builder)
    {
        builder.ToTable("AttendancePeriodLocks");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.FromDate).IsRequired();
        builder.Property(x => x.ToDate).IsRequired();
        builder.Property(x => x.LockedBy).IsRequired();
        builder.Property(x => x.LockedAt).IsRequired();

        builder.HasIndex(x => new { x.ParkingLotId, x.FromDate, x.ToDate });
    }
}
