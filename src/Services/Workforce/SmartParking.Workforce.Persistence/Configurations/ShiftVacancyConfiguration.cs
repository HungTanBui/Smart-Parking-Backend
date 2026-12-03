using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Persistence.Configurations;

/// <summary>Maps <see cref="ShiftVacancy"/>.</summary>
public class ShiftVacancyConfiguration : IEntityTypeConfiguration<ShiftVacancy>
{
    /// <summary>Configures persistence for shift vacancies.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<ShiftVacancy> builder)
    {
        builder.ToTable("ShiftVacancies");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ShiftName).HasMaxLength(ShiftVacancy.ShiftNameMaxLength).IsRequired();
        builder.Property(x => x.PositionName).HasMaxLength(LotPosition.NameMaxLength).IsRequired();
        builder.Property(x => x.StartsAt).IsRequired();
        builder.Property(x => x.EndsAt).IsRequired();
        builder.Property(x => x.Reason).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.CreatedBy).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.HasIndex(x => new { x.ParkingLotId, x.Status, x.WorkDate });
        builder.HasOne<Shift>()
            .WithMany()
            .HasForeignKey(x => x.ShiftId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LotPosition>()
            .WithMany()
            .HasForeignKey(x => x.PositionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LeaveRequest>()
            .WithMany()
            .HasForeignKey(x => x.LeaveRequestId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
