using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Persistence.Configurations;

/// <summary>Maps User storage and indexes.</summary>
public class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <summary>Configures the User table and its indexes.</summary>
    /// <param name="builder">The entity type builder.</param>
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(x => x.UserId);

        builder.Property(x => x.UserId)
            .HasDefaultValueSql("NEWID()");

        builder.Property(x => x.Email)
            .HasMaxLength(256)
            .IsRequired();

        builder.HasIndex(x => x.Email)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.Property(x => x.IsDeleted)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.DeletedAt);

        builder.HasQueryFilter(x => !x.IsDeleted);
        builder.HasIndex(x => x.PhoneNumber).HasFilter("[IsDeleted] = 0 AND [PhoneNumber] IS NOT NULL");
        builder.HasIndex(x => new { x.CreatedAt, x.UserId }).HasFilter("[IsDeleted] = 0");

        builder.Property(x => x.Password)
            .HasMaxLength(512);

        builder.Property(x => x.GoogleSubject)
            .HasMaxLength(255);

        builder.HasIndex(x => x.GoogleSubject)
            .IsUnique()
            .HasFilter("[GoogleSubject] IS NOT NULL");

        builder.Property(x => x.VneidSubject)
            .HasMaxLength(255);

        builder.HasIndex(x => x.VneidSubject)
            .IsUnique()
            .HasFilter("[VneidSubject] IS NOT NULL");

        builder.Property(x => x.FullName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.PhoneNumber)
            .HasMaxLength(20);

        builder.Property(x => x.AvatarUrl)
            .HasMaxLength(500);

        builder.Property(x => x.IsEmailVerified)
            .HasDefaultValue(false);

        builder.HasOne(x => x.Role)
            .WithMany(x => x.Users)
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
