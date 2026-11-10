using Microsoft.EntityFrameworkCore;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Shared.Contracts.Seed;

namespace SmartParking.Identity.Persistence.Seed;

/// <summary>
/// Creates the demo manager and demo staff (fixed IDs from <see cref="DemoAccounts"/>) so every local run has a
/// full shift schedule to look at. Existing accounts are left untouched.
/// </summary>
public static class DemoAccountSeeder
{
    /// <summary>Adds the demo accounts that do not exist yet.</summary>
    /// <param name="context">The Identity database context.</param>
    /// <param name="password">Plain password for every demo account.</param>
    /// <returns>The number of accounts created.</returns>
    public static async Task<int> SeedAsync(IdentityDbContext context, string password)
    {
        var accounts = new List<(DemoAccount Account, int RoleId)>
        {
            (DemoAccounts.Manager, Roles.ManagerId),
            (DemoAccounts.OutdoorManager, Roles.ManagerId),
        };
        accounts.AddRange(DemoAccounts.Staff.Select(s => (s, Roles.StaffId)));
        accounts.AddRange(DemoAccounts.OutdoorStaff.Select(s => (s, Roles.StaffId)));

        var ids = accounts.Select(a => a.Account.UserId).ToList();
        var emails = accounts.Select(a => a.Account.Email).ToList();
        var existing = await context.Users
            .Where(u => ids.Contains(u.UserId) || emails.Contains(u.Email))
            .Select(u => new { u.UserId, u.Email })
            .ToListAsync();

        var hash = BCrypt.Net.BCrypt.HashPassword(password);
        var created = 0;
        foreach (var (account, roleId) in accounts)
        {
            if (existing.Any(u => u.UserId == account.UserId || u.Email == account.Email))
            {
                continue;
            }

            var accountHash = account.Password is null ? hash : BCrypt.Net.BCrypt.HashPassword(account.Password);
            var user = User.Create(account.Email, accountHash, account.FullName, phoneNumber: null, roleId: roleId);
            user.MarkEmailAsVerified();
            var entry = context.Users.Add(user);
            entry.Property(u => u.UserId).CurrentValue = account.UserId;
            created++;
        }

        if (created > 0)
        {
            await context.SaveChangesAsync();
        }

        return created;
    }
}
