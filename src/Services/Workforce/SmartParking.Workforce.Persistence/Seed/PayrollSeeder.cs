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
    /// Gives every demo account without one a salary profile, one per kind of contract so the payroll demo shows
    /// every rule: full-time with allowances, shift lead with dependants, part-time, probation, seasonal, managers.
    /// </summary>
    /// <param name="context">The Workforce database (defaults already seeded).</param>
    /// <param name="now">The current time.</param>
    /// <returns>The number of profiles added.</returns>
    public static async Task<int> SeedDemoProfilesAsync(WorkforceDbContext context, DateTimeOffset now)
    {
        var grades = await context.PayGrades.ToDictionaryAsync(g => g.Code, g => g.Id);
        var existing = (await context.SalaryProfiles.Select(p => p.StaffUserId).ToListAsync()).ToHashSet();
        SalaryTerms Terms(ContractType contract, string grade, decimal hourly, decimal responsibility, decimal meal, int dependents, bool longTerm, DateOnly start) =>
            new(contract, grades[grade], hourly, responsibility, meal, dependents, longTerm, start);

        var underground = DemoAccounts.Staff;
        var outdoor = DemoAccounts.OutdoorStaff;
        var plan = new List<(Guid UserId, SalaryTerms Terms)>
        {
            (DemoAccounts.Manager.UserId, Terms(ContractType.FullTime, "MGR-2", 0, 0, 0, 1, true, new DateOnly(2021, 3, 1))),
            (DemoAccounts.OutdoorManager.UserId, Terms(ContractType.FullTime, "MGR-1", 0, 0, 0, 0, true, new DateOnly(2023, 8, 1))),
            (underground[0].UserId, Terms(ContractType.FullTime, "STAFF-3", 0, 500_000, 730_000, 0, true, new DateOnly(2019, 5, 6))),
            (underground[1].UserId, Terms(ContractType.FullTime, "LEAD-1", 0, 0, 730_000, 2, true, new DateOnly(2020, 6, 1))),
            (underground[2].UserId, Terms(ContractType.PartTime, "STAFF-1", 32_000, 0, 0, 0, true, new DateOnly(2025, 2, 3))),
            (underground[3].UserId, Terms(ContractType.Probation, "STAFF-2", 0, 0, 730_000, 0, false, DateOnly.FromDateTime(now.AddMonths(-2).UtcDateTime))),
            (underground[4].UserId, Terms(ContractType.Seasonal, "STAFF-1", 30_000, 0, 0, 0, false, new DateOnly(2026, 9, 1))),
            (underground[5].UserId, Terms(ContractType.FullTime, "STAFF-2", 0, 0, 730_000, 1, true, new DateOnly(2024, 1, 2))),
            (outdoor[0].UserId, Terms(ContractType.FullTime, "STAFF-3", 0, 500_000, 730_000, 0, true, new DateOnly(2022, 4, 4))),
            (outdoor[1].UserId, Terms(ContractType.FullTime, "LEAD-1", 0, 0, 730_000, 1, true, new DateOnly(2021, 9, 1)))
        };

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
