using Microsoft.EntityFrameworkCore;
using SmartParking.Shared.Contracts.Seed;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Services;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Seed;

/// <summary>
/// Seeds what payroll cannot work without (2026 statutory rules, a pay scale, the public holidays) into an empty
/// database, and, for the demo, salary profiles of the demo managers and staff.
/// </summary>
public static class PayrollSeeder
{
    /// <summary>
    /// Adds the default rules, grades and holidays to tables that are still empty.
    /// </summary>
    /// <param name="context">The Workforce database.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The number of rows added.</returns>
    public static async Task<int> SeedDefaultsAsync(WorkforceDbContext context, DateTimeOffset now)
    {
        if (!await context.PayrollRuleSets.AnyAsync())
        {
            context.PayrollRuleSets.AddRange(PayrollDefaults.RuleSets(now));
        }

        if (!await context.PayGrades.AnyAsync())
        {
            context.PayGrades.AddRange(PayrollDefaults.Grades());
        }

        if (!await context.PublicHolidays.AnyAsync())
        {
            context.PublicHolidays.AddRange(PayrollDefaults.Holidays());
        }

        return await context.SaveChangesAsync();
    }

    /// <summary>
    /// Gives every demo account without one a salary profile: the managers a manager grade, the staff a mix of
    /// grades and contracts so the payroll demo shows the different rules.
    /// </summary>
    /// <param name="context">The Workforce database (defaults already seeded).</param>
    /// <param name="now">The current time.</param>
    /// <returns>The number of profiles added.</returns>
    public static async Task<int> SeedDemoProfilesAsync(WorkforceDbContext context, DateTimeOffset now)
    {
        var grades = await context.PayGrades.ToDictionaryAsync(g => g.Code);
        var existing = (await context.SalaryProfiles.Select(p => p.StaffUserId).ToListAsync()).ToHashSet();
        var start = new DateOnly(2024, 1, 2);
        var plan = new List<(Guid UserId, SalaryTerms Terms)>();
        foreach (var manager in new[] { DemoAccounts.Manager, DemoAccounts.OutdoorManager })
        {
            plan.Add((manager.UserId, new SalaryTerms(ContractType.FullTime, grades["MGR-2"].Id, 0, 0, 0, 1, true, new DateOnly(2021, 3, 1))));
        }

        var staff = DemoAccounts.Staff.Concat(DemoAccounts.OutdoorStaff).ToList();
        for (var i = 0; i < staff.Count; i++)
        {
            var terms = (i % 4) switch
            {
                0 => new SalaryTerms(ContractType.FullTime, grades["STAFF-3"].Id, 0, 500_000, 730_000, 0, true, start),
                1 => new SalaryTerms(ContractType.FullTime, grades["LEAD-1"].Id, 0, 0, 730_000, 2, true, new DateOnly(2020, 6, 1)),
                2 => new SalaryTerms(ContractType.PartTime, grades["STAFF-1"].Id, 32_000, 0, 0, 0, true, start),
                _ => new SalaryTerms(ContractType.Probation, grades["STAFF-2"].Id, 0, 0, 730_000, 0, false, new DateOnly(2026, 10, 1))
            };
            plan.Add((staff[i].UserId, terms));
        }

        var added = 0;
        foreach (var (userId, terms) in plan.Where(p => !existing.Contains(p.UserId)))
        {
            context.SalaryProfiles.Add(SalaryProfile.Create(userId, terms, DemoAccounts.Manager.UserId, now));
            added++;
        }

        await context.SaveChangesAsync();
        return added;
    }
}
