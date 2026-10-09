using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Infrastructure.Persistence.Configurations;

public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.HasKey(x => x.RoleId);

        builder.Property(x => x.RoleId)
            .HasDefaultValueSql("NEWID()");

        builder.Property(x => x.RoleName)
            .HasMaxLength(100)
            .IsRequired();

        builder.HasIndex(x => x.RoleName)
            .IsUnique();

        builder.Property(x => x.Description)
            .HasMaxLength(500);

        builder.HasData(
            new { RoleId = SmartParking.Identity.Domain.Constants.Roles.AdminId, RoleName = SmartParking.Identity.Domain.Constants.Roles.Admin, Description = "System Administrator" },
            new { RoleId = SmartParking.Identity.Domain.Constants.Roles.ManagerId, RoleName = SmartParking.Identity.Domain.Constants.Roles.Manager, Description = "Parking Lot Manager" },
            new { RoleId = SmartParking.Identity.Domain.Constants.Roles.StaffId, RoleName = SmartParking.Identity.Domain.Constants.Roles.Staff, Description = "Parking Lot Staff" },
            new { RoleId = SmartParking.Identity.Domain.Constants.Roles.UserId, RoleName = SmartParking.Identity.Domain.Constants.Roles.User, Description = "Standard Customer / User" }
        );
    }
}
