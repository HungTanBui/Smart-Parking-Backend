using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Infrastructure.Persistence.Configurations;

public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.HasKey(x => x.RoleId);

        builder.Property(x => x.RoleId)
            .ValueGeneratedNever();

        builder.Property(x => x.RoleName)
            .HasMaxLength(100)
            .IsRequired();

        builder.HasIndex(x => x.RoleName)
            .IsUnique();

        builder.Property(x => x.Description)
            .HasMaxLength(500);

        builder.HasData(
            new { RoleId = Roles.AdminId, RoleName = Roles.Admin, Description = "System Administrator" },
            new { RoleId = Roles.ManagerId, RoleName = Roles.Manager, Description = "Parking Lot Manager" },
            new { RoleId = Roles.StaffId, RoleName = Roles.Staff, Description = "Parking Lot Staff" },
            new { RoleId = Roles.UserId, RoleName = Roles.User, Description = "Standard Customer / User" }
        );
    }
}
