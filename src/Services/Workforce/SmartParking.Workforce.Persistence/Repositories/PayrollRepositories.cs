using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

/// <summary>EF Core storage of the payroll setup and payroll periods.</summary>
/// <param name="db">The Workforce database.</param>
public sealed class PayrollRepository(WorkforceDbContext db) : IPayrollRepository
{
    private static readonly PayrollPeriodStatus[] Released = [PayrollPeriodStatus.Finalized, PayrollPeriodStatus.Paid];

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayrollRuleSet>> GetRuleSetsAsync(CancellationToken ct = default) =>
        await db.PayrollRuleSets.OrderByDescending(x => x.EffectiveFrom).ToListAsync(ct);

    /// <inheritdoc />
    public Task<PayrollRuleSet?> GetRuleSetInForceAsync(DateOnly date, CancellationToken ct = default) =>
        db.PayrollRuleSets.Where(x => x.EffectiveFrom <= date).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);

    /// <inheritdoc />
    public Task<PayrollRuleSet?> GetRuleSetAsync(Guid id, CancellationToken ct = default) =>
        db.PayrollRuleSets.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public Task<bool> RuleSetStartsOnAsync(DateOnly effectiveFrom, CancellationToken ct = default) =>
        db.PayrollRuleSets.AnyAsync(x => x.EffectiveFrom == effectiveFrom, ct);

    /// <inheritdoc />
    public void Add(PayrollRuleSet ruleSet) => db.PayrollRuleSets.Add(ruleSet);

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayGrade>> GetGradesAsync(Guid? parkingLotId, bool includeInactive, CancellationToken ct = default) =>
        await db.PayGrades.Where(x => x.ParkingLotId == parkingLotId && (includeInactive || x.IsActive))
            .OrderBy(x => x.Category).ThenBy(x => x.Level).ToListAsync(ct);

    /// <inheritdoc />
    public Task<PayGrade?> GetGradeAsync(Guid id, CancellationToken ct = default) => db.PayGrades.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public Task<bool> GradeCodeTakenAsync(Guid parkingLotId, string code, Guid? exceptId, CancellationToken ct = default) =>
        db.PayGrades.AnyAsync(x => x.ParkingLotId == parkingLotId && x.Code == code && x.Id != exceptId, ct);

    /// <inheritdoc />
    public Task<bool> LotHasGradesAsync(Guid parkingLotId, CancellationToken ct = default) =>
        db.PayGrades.AnyAsync(x => x.ParkingLotId == parkingLotId, ct);

    /// <inheritdoc />
    public void Add(PayGrade grade) => db.PayGrades.Add(grade);

    /// <inheritdoc />
    public Task<SalaryProfile?> GetProfileAsync(Guid staffUserId, CancellationToken ct = default) =>
        db.SalaryProfiles.Include(x => x.PayGrade).FirstOrDefaultAsync(x => x.StaffUserId == staffUserId, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<SalaryProfile>> GetProfilesAsync(IReadOnlyCollection<Guid> staffUserIds, CancellationToken ct = default) =>
        staffUserIds.Count == 0
            ? []
            : await db.SalaryProfiles.Include(x => x.PayGrade).Where(x => staffUserIds.Contains(x.StaffUserId)).ToListAsync(ct);

    /// <inheritdoc />
    public void Add(SalaryProfile profile) => db.SalaryProfiles.Add(profile);

    /// <inheritdoc />
    public Task<LotPayrollSetting?> GetLotSettingAsync(Guid parkingLotId, CancellationToken ct = default) =>
        db.LotPayrollSettings.FirstOrDefaultAsync(x => x.ParkingLotId == parkingLotId, ct);

    /// <inheritdoc />
    public void Add(LotPayrollSetting setting) => db.LotPayrollSettings.Add(setting);

    /// <inheritdoc />
    public async Task<IReadOnlyList<HolidayOn>> GetHolidaysAsync(DateOnly from, DateOnly to, Guid? parkingLotId, CancellationToken ct = default)
    {
        var days = await db.PublicHolidays
            .Where(x => (x.ParkingLotId == null || (parkingLotId != null && x.ParkingLotId == parkingLotId))
                        && ((x.Date >= from && x.Date <= to) || (x.RepeatsYearly && x.Date <= to)))
            .ToListAsync(ct);
        return days
            .SelectMany(h => h.DatesIn(from, to).Select(date => new HolidayOn(h, date)))
            .OrderBy(x => x.Date).ThenBy(x => x.Holiday.ParkingLotId != null)
            .ToList();
    }

    /// <inheritdoc />
    public Task<PublicHoliday?> GetHolidayAsync(Guid id, CancellationToken ct = default) => db.PublicHolidays.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public async Task<bool> HolidayExistsAsync(DateOnly date, bool repeatsYearly, Guid? parkingLotId, CancellationToken ct = default) =>
        (await db.PublicHolidays
            .Where(x => (x.ParkingLotId == null || (parkingLotId != null && x.ParkingLotId == parkingLotId))
                        && x.Date.Month == date.Month && x.Date.Day == date.Day)
            .ToListAsync(ct))
        .Any(x => x.Overlaps(date, repeatsYearly));

    /// <inheritdoc />
    public void Add(PublicHoliday holiday) => db.PublicHolidays.Add(holiday);

    /// <inheritdoc />
    public void Remove(PublicHoliday holiday) => db.PublicHolidays.Remove(holiday);

    /// <inheritdoc />
    public Task<PayrollPeriod?> GetPeriodAsync(Guid id, CancellationToken ct = default) =>
        db.PayrollPeriods.Include(x => x.Payslips).ThenInclude(x => x.Lines).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public Task<bool> PeriodExistsAsync(Guid parkingLotId, int year, int month, CancellationToken ct = default) =>
        db.PayrollPeriods.AnyAsync(x => x.ParkingLotId == parkingLotId && x.Year == year && x.Month == month, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayrollPeriod>> GetPeriodsAsync(Guid? parkingLotId, PayrollPeriodStatus? status, CancellationToken ct = default)
    {
        var query = db.PayrollPeriods.AsQueryable();
        if (parkingLotId is { } lotId)
        {
            query = query.Where(x => x.ParkingLotId == lotId);
        }

        if (status is { } s)
        {
            query = query.Where(x => x.Status == s);
        }

        return await query.OrderByDescending(x => x.Year).ThenByDescending(x => x.Month).ToListAsync(ct);
    }

    /// <inheritdoc />
    public void Add(PayrollPeriod period) => db.PayrollPeriods.Add(period);

    /// <inheritdoc />
    public async Task<IReadOnlyList<(Payslip Payslip, PayrollPeriod Period)>> GetReleasedPayslipsAsync(Guid staffUserId, CancellationToken ct = default)
    {
        var rows = await db.Payslips.Include(x => x.Lines)
            .Where(x => x.StaffUserId == staffUserId)
            .Join(db.PayrollPeriods.Where(p => Released.Contains(p.Status)), s => s.PayrollPeriodId, p => p.Id, (s, p) => new { s, p })
            .OrderByDescending(x => x.p.Year).ThenByDescending(x => x.p.Month)
            .ToListAsync(ct);
        return rows.Select(x => (x.s, x.p)).ToList();
    }
}

/// <summary>EF Core storage of overtime, leave and shift swap requests.</summary>
/// <param name="db">The Workforce database.</param>
public sealed class StaffRequestRepository(WorkforceDbContext db) : IStaffRequestRepository
{
    private static readonly RequestStatus[] OpenLeave = [RequestStatus.Pending, RequestStatus.Approved];
    private static readonly RequestStatus[] OpenSwap = [RequestStatus.Pending, RequestStatus.Accepted];

    /// <inheritdoc />
    public void Add(OvertimeRequest request) => db.OvertimeRequests.Add(request);

    /// <inheritdoc />
    public Task<OvertimeRequest?> GetOvertimeAsync(Guid id, CancellationToken ct = default) => db.OvertimeRequests.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<OvertimeRequest>> GetOvertimeByLotAsync(Guid parkingLotId, OvertimeStatus? status, CancellationToken ct = default) =>
        await db.OvertimeRequests.Where(x => x.ParkingLotId == parkingLotId && (status == null || x.Status == status))
            .OrderByDescending(x => x.CreatedAt).ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<OvertimeRequest>> GetOvertimeOfStaffAsync(Guid staffUserId, CancellationToken ct = default) =>
        await db.OvertimeRequests.Where(x => x.StaffUserId == staffUserId).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<OvertimeRequest>> GetOpenOvertimeOfAssignmentAsync(Guid assignmentId, CancellationToken ct = default) =>
        await db.OvertimeRequests.Where(x => x.ShiftAssignmentId == assignmentId && x.Status != OvertimeStatus.Rejected).ToListAsync(ct);

    /// <inheritdoc />
    public async Task<int> GetApprovedOvertimeMinutesAsync(Guid staffUserId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        await db.OvertimeRequests
            .Where(x => x.StaffUserId == staffUserId && x.Status == OvertimeStatus.Approved && x.WorkDate >= from && x.WorkDate <= to)
            .SumAsync(x => (int?)x.Minutes, ct) ?? 0;

    /// <inheritdoc />
    public async Task<IReadOnlyList<OvertimeRequest>> GetApprovedOvertimeByLotAsync(Guid parkingLotId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        await db.OvertimeRequests
            .Where(x => x.ParkingLotId == parkingLotId && x.Status == OvertimeStatus.Approved && x.WorkDate >= from && x.WorkDate <= to)
            .ToListAsync(ct);

    /// <inheritdoc />
    public void Add(LeaveRequest request) => db.LeaveRequests.Add(request);

    /// <inheritdoc />
    public Task<LeaveRequest?> GetLeaveAsync(Guid id, CancellationToken ct = default) => db.LeaveRequests.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<LeaveRequest>> GetLeaveByLotAsync(Guid parkingLotId, RequestStatus? status, CancellationToken ct = default) =>
        await db.LeaveRequests.Where(x => x.ParkingLotId == parkingLotId && (status == null || x.Status == status))
            .OrderByDescending(x => x.CreatedAt).ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<LeaveRequest>> GetLeaveOfStaffAsync(Guid staffUserId, CancellationToken ct = default) =>
        await db.LeaveRequests.Where(x => x.StaffUserId == staffUserId).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<LeaveRequest>> GetOpenLeaveOverlappingAsync(Guid staffUserId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        await db.LeaveRequests
            .Where(x => x.StaffUserId == staffUserId && OpenLeave.Contains(x.Status) && x.FromDate <= to && x.ToDate >= from)
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<LeaveRequest>> GetApprovedLeaveAsync(IReadOnlyCollection<Guid> staffUserIds, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        staffUserIds.Count == 0
            ? []
            : await db.LeaveRequests
                .Where(x => staffUserIds.Contains(x.StaffUserId) && x.Status == RequestStatus.Approved && x.FromDate <= to && x.ToDate >= from)
                .ToListAsync(ct);

    /// <inheritdoc />
    public void Add(ShiftSwapRequest request) => db.ShiftSwapRequests.Add(request);

    /// <inheritdoc />
    public Task<ShiftSwapRequest?> GetSwapAsync(Guid id, CancellationToken ct = default) => db.ShiftSwapRequests.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShiftSwapRequest>> GetSwapsByLotAsync(Guid parkingLotId, RequestStatus? status, CancellationToken ct = default) =>
        await db.ShiftSwapRequests.Where(x => x.ParkingLotId == parkingLotId && (status == null || x.Status == status))
            .OrderByDescending(x => x.CreatedAt).ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShiftSwapRequest>> GetSwapsOfStaffAsync(Guid staffUserId, CancellationToken ct = default) =>
        await db.ShiftSwapRequests.Where(x => x.RequesterId == staffUserId || x.ColleagueId == staffUserId)
            .OrderByDescending(x => x.CreatedAt).ToListAsync(ct);

    /// <inheritdoc />
    public Task<bool> AssignmentInOpenSwapAsync(Guid assignmentId, CancellationToken ct = default) =>
        db.ShiftSwapRequests.AnyAsync(x => OpenSwap.Contains(x.Status) &&
                                           (x.RequesterAssignmentId == assignmentId || x.ColleagueAssignmentId == assignmentId), ct);
}
