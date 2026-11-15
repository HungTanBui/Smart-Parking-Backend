using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Payroll;
using SmartParking.Workforce.Persistence.Seed;

namespace SmartParking.Workforce.API.Seed;

/// <summary>
/// Demo payroll through the real commands: the older history month of each demo lot and of the managers is computed,
/// approved, finalized and paid (staff see their payslips); the latest month stays a draft for the manager to work on.
/// </summary>
public static class DemoPayrollSeeder
{
    /// <summary>Who the demo approvals are recorded for.</summary>
    public static readonly Guid DemoAdminId = Guid.Parse("d0000000-0000-4000-8000-0000000000a1");

    /// <summary>
    /// Creates the demo periods that do not exist yet.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="lots">The demo lots with their managers.</param>
    /// <param name="now">The current time.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The number of periods created.</returns>
    public static async Task<int> SeedAsync(ISender sender, IReadOnlyList<(Guid LotId, Guid ManagerId)> lots, DateTimeOffset now, CancellationToken ct = default)
    {
        var months = DemoRequestsSeeder.HistoryMonths(now);
        var created = 0;
        foreach (var (first, released) in new[] { (months[0], true), (months[1], false) })
        {
            foreach (var (lotId, managerId) in lots)
            {
                created += await CreateAsync(sender, lotId, managerId, first, released, ct);
            }

            created += await CreateAsync(sender, null, DemoAdminId, first, released, ct);
        }

        return created;
    }

    /// <summary>
    /// Creates one period and, when released, takes it to Paid on the 5th of the next month.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="lotId">The lot, or null for the managers.</param>
    /// <param name="by">Who creates it.</param>
    /// <param name="first">The first day of the month.</param>
    /// <param name="released">Whether to approve, finalize and pay it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>1 when created, 0 when it already existed.</returns>
    private static async Task<int> CreateAsync(ISender sender, Guid? lotId, Guid by, DateOnly first, bool released, CancellationToken ct)
    {
        PayrollPeriodDto period;
        try
        {
            period = await sender.Send(new CreatePayrollPeriodCommand(lotId, first.Year, first.Month, by), ct);
        }
        catch (ConflictException)
        {
            return 0; // seeded on an earlier start
        }

        if (released)
        {
            var id = period.Period.Id;
            await sender.Send(new ChangePayrollPeriodCommand(id, PayrollPeriodAction.Approve, DemoAdminId, null), ct);
            await sender.Send(new ChangePayrollPeriodCommand(id, PayrollPeriodAction.Finalize, DemoAdminId, null), ct);
            await sender.Send(new ChangePayrollPeriodCommand(id, PayrollPeriodAction.MarkPaid, DemoAdminId, first.AddMonths(1).AddDays(4)), ct);
        }

        return 1;
    }
}
