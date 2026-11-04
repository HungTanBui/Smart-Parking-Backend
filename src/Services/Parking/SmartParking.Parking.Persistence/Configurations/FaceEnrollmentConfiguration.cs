using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Infrastructure.Persistence.Configurations;

public class FaceEnrollmentConfiguration : IEntityTypeConfiguration<FaceEnrollment>
{
    /// <summary>Configures persistence for encrypted face enrollments.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<FaceEnrollment> builder)
    {
        builder.ToTable("FaceEnrollments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EncryptedTemplate);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ConsentAt).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.RejectReason).HasMaxLength(500);
        builder.Property(x => x.EncryptedPhotos);

        builder.HasIndex(x => new { x.StaffUserId, x.CreatedAt });
        builder.HasIndex(x => new { x.StaffUserId, x.Status });
    }
}
