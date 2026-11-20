using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Payroll;
using SmartParking.Workforce.Persistence.Seed;

namespace SmartParking.Workforce.API.Seed;

/// <summary>
/// Demo payroll through the real commands, run by each demo lot's manager: the older history month is computed,
/// approved, finalized and paid (staff see their payslips); the latest month stays a draft for the manager to work on.
/// </summary>
public static class DemoPayrollSeeder
{
    /// <summary>
    /// Gives each demo lot its own pay scale (and moves its staff onto it), then creates the demo periods that do not
    /// exist yet.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="lots">The demo lots with their managers.</param>
    /// <param name="now">The current time.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The number of periods created.</returns>
    public static async Task<int> SeedAsync(ISender sender, IReadOnlyList<(Guid LotId, Guid ManagerId)> lots, DateTimeOffset now, CancellationToken ct = default)
    {
        foreach (var (lotId, _) in lots)
        {
            await sender.Send(new GetPayGradesQuery(lotId, false), ct);
        }

        var months = DemoRequestsSeeder.HistoryMonths(now);
        var created = 0;
        foreach (var (first, released) in new[] { (months[0], true), (months[1], false) })
        {
            foreach (var (lotId, managerId) in lots)
            {
                created += await CreateAsync(sender, lotId, managerId, first, released, ct);
            }
        }

        return created;
    }

    /// <summary>
    /// Creates one period of a lot and, when released, takes it to Paid on the 5th of the next month.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="managerId">The lot's manager, who runs its payroll.</param>
    /// <param name="first">The first day of the month.</param>
    /// <param name="released">Whether to approve, finalize and pay it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>1 when created, 0 when it already existed.</returns>
    private static async Task<int> CreateAsync(ISender sender, Guid lotId, Guid managerId, DateOnly first, bool released, CancellationToken ct)
    {
        PayrollPeriodDto period;
        try
        {
            period = await sender.Send(new CreatePayrollPeriodCommand(lotId, first.Year, first.Month, managerId), ct);
        }
        catch (ConflictException)
        {
            return 0; // seeded on an earlier start
        }

        if (released)
        {
            var id = period.Period.Id;
            await sender.Send(new ChangePayrollPeriodCommand(id, lotId, PayrollPeriodAction.Approve, managerId, null), ct);
            await sender.Send(new ChangePayrollPeriodCommand(id, lotId, PayrollPeriodAction.Finalize, managerId, null), ct);
            await sender.Send(new ChangePayrollPeriodCommand(id, lotId, PayrollPeriodAction.MarkPaid, managerId, first.AddMonths(1).AddDays(4)), ct);
        }

        return 1;
    }
}
