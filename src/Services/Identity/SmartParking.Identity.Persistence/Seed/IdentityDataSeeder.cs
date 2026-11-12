using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;

using SmartParking.Identity.Persistence;

namespace SmartParking.Identity.Persistence.Seed;

/// <summary>
/// Provides seed data initialization for Identity service including default roles, administrator, and staff accounts.
/// </summary>
public static class IdentityDataSeeder
{
    /// <summary>
    /// Seeds predefined roles, default administrator, and initial operating staff accounts if they do not exist,
    /// or ensures their passwords and verification states remain up to date.
    /// </summary>
    /// <param name="context">The database context for Identity service.</param>
    /// <param name="configuration">The application configuration provider containing seed credentials.</param>
    /// <param name="passwordHasher">Password hashing abstraction.</param>
    /// <returns>A task representing the asynchronous seeding operation.</returns>
    public static async Task SeedAsync(
        IdentityDbContext context,
        IConfiguration configuration,
        IPasswordHasher passwordHasher)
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

        // 2. Seed Default System Admin Account from appsettings.json / env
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
                password: passwordHasher.Hash(adminPassword),
                fullName: adminFullName,
                phoneNumber: adminPhoneNumber,
                roleId: Roles.AdminId
            );

            // Mark Admin account as verified so it can log in immediately
            adminUser.MarkEmailAsVerified();

            await context.Users.AddAsync(adminUser);
            await context.SaveChangesAsync();
        }
        else
        {
            // Ensure admin password matches current configured password
            if (string.IsNullOrEmpty(existingAdmin.Password) || !passwordHasher.Verify(adminPassword, existingAdmin.Password))
            {
                existingAdmin.ChangePassword(passwordHasher.Hash(adminPassword));
            }
            if (!existingAdmin.IsEmailVerified)
            {
                existingAdmin.MarkEmailAsVerified();
            }
            if (context.ChangeTracker.HasChanges())
            {
                await context.SaveChangesAsync();
            }
        }

        // 3. Seed Default Staff Accounts (Staff 1 and Staff 2)
        var staffAccounts = new List<(string EmailKey, string DefaultEmail, string PasswordKey, string DefaultPassword, string NameKey, string DefaultName, string PhoneKey, string DefaultPhone)>
        {
            (
                "DefaultStaff:Email", "staff@gmail.com",
                "DefaultStaff:Password", "Staff@123456",
                "DefaultStaff:FullName", "Staff 1",
                "DefaultStaff:PhoneNumber", "0900000002"
            ),
            (
                "DefaultStaff2:Email", "staff2@gmail.com",
                "DefaultStaff2:Password", "Staff@123456",
                "DefaultStaff2:FullName", "Staff 2",
                "DefaultStaff2:PhoneNumber", "0900000003"
            )
        };

        foreach (var staff in staffAccounts)
        {
            var staffEmail = configuration[staff.EmailKey] ?? staff.DefaultEmail;
            var staffPassword = configuration[staff.PasswordKey] ?? staff.DefaultPassword;
            var staffFullName = configuration[staff.NameKey] ?? staff.DefaultName;
            var staffPhoneNumber = configuration[staff.PhoneKey] ?? staff.DefaultPhone;

            var normalizedStaffEmail = staffEmail.Trim().ToLowerInvariant();
            var existingStaff = await context.Users
                .FirstOrDefaultAsync(u => u.Email == normalizedStaffEmail);

            if (existingStaff == null)
            {
                var staffUser = User.Create(
                    email: normalizedStaffEmail,
                    password: passwordHasher.Hash(staffPassword),
                    fullName: staffFullName,
                    phoneNumber: staffPhoneNumber,
                    roleId: Roles.StaffId
                );

                staffUser.MarkEmailAsVerified();

                await context.Users.AddAsync(staffUser);
                await context.SaveChangesAsync();
            }
            else
            {
                if (string.IsNullOrEmpty(existingStaff.Password) || !passwordHasher.Verify(staffPassword, existingStaff.Password))
                {
                    existingStaff.ChangePassword(passwordHasher.Hash(staffPassword));
                }
                if (!existingStaff.IsEmailVerified)
                {
                    existingStaff.MarkEmailAsVerified();
                }
                if (context.ChangeTracker.HasChanges())
                {
                    await context.SaveChangesAsync();
                }
            }
        }
    }
}
