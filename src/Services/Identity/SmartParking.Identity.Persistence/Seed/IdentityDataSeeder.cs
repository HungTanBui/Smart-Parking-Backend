using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;

using SmartParking.Identity.Persistence;

namespace SmartParking.Identity.Persistence.Seed;

public static class IdentityDataSeeder
{
    public static async Task SeedAsync(IdentityDbContext context, IConfiguration configuration)
    {
        // 1. Seed Roles
        var rolesToSeed = new List<(int Id, string Name, string Description)>
        {
            (Roles.AdminId, Roles.Admin, "System Administrator"),
            (Roles.ManagerId, Roles.Manager, "Parking Lot Manager"),
            (Roles.StaffId, Roles.Staff, "Parking Lot Staff"),
            (Roles.UserId, Roles.User, "Standard Customer / User")
        };

        var existingRoles = await context.Roles.ToListAsync();

        foreach (var (id, name, desc) in rolesToSeed)
        {
            var existingRole = existingRoles.FirstOrDefault(r => r.RoleId == id || r.RoleName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (existingRole == null)
            {
                var role = Role.Create(name, desc, id);
                await context.Roles.AddAsync(role);
            }
        }

        if (context.ChangeTracker.HasChanges())
        {
            await context.SaveChangesAsync();
        }

        // 2. Seed Default System Admin Account from appsettings.json
        var adminEmail = configuration["DefaultAdmin:Email"] ?? "admin@gmail.com";
        var adminPassword = configuration["DefaultAdmin:Password"] ?? "Admin@123456"; // NOSONAR
        var adminFullName = configuration["DefaultAdmin:FullName"] ?? "System Administrator";
        var adminPhoneNumber = configuration["DefaultAdmin:PhoneNumber"] ?? "0900000000";

        var normalizedAdminEmail = adminEmail.Trim().ToLowerInvariant();
        var existingAdmin = await context.Users
            .FirstOrDefaultAsync(u => u.Email == normalizedAdminEmail);

        if (existingAdmin == null)
        {
            var adminUser = User.Create(
                email: normalizedAdminEmail,
                password: BCrypt.Net.BCrypt.HashPassword(adminPassword),
                fullName: adminFullName,
                phoneNumber: adminPhoneNumber,
                roleId: Roles.AdminId
            );

            // Mark Admin account as verified so it can log in immediately
            context.Entry(adminUser).Property(u => u.IsEmailVerified).CurrentValue = true;

            await context.Users.AddAsync(adminUser);
            await context.SaveChangesAsync();
        }

        // 3. Seed Default Staff Account
        var staffEmail = configuration["DefaultStaff:Email"] ?? "staff@gmail.com";
        var staffPassword = configuration["DefaultStaff:Password"] ?? "Staff@123456";
        var staffFullName = configuration["DefaultStaff:FullName"] ?? "Nhân viên vận hành bãi xe";
        var staffPhoneNumber = configuration["DefaultStaff:PhoneNumber"] ?? "0900000002";

        var normalizedStaffEmail = staffEmail.Trim().ToLowerInvariant();
        var existingStaff = await context.Users
            .FirstOrDefaultAsync(u => u.Email == normalizedStaffEmail);

        if (existingStaff == null)
        {
            var staffUser = User.Create(
                email: normalizedStaffEmail,
                password: BCrypt.Net.BCrypt.HashPassword(staffPassword),
                fullName: staffFullName,
                phoneNumber: staffPhoneNumber,
                roleId: Roles.StaffId
            );

            staffUser.MarkEmailAsVerified();

            await context.Users.AddAsync(staffUser);
            await context.SaveChangesAsync();
        }
    }
}
