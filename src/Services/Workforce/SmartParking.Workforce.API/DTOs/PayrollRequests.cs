using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.API.DTOs;

/// <summary>Body of creating or updating a pay grade.</summary>
/// <param name="Code">Code, for example STAFF-1.</param>
/// <param name="Title">Title.</param>
/// <param name="Category">Staff, ShiftLead or Manager.</param>
/// <param name="Level">Level 1 to 20.</param>
/// <param name="MonthlySalary">Monthly salary.</param>
/// <param name="PositionAllowance">Position allowance.</param>
/// <param name="IsActive">Whether it can be given.</param>
public sealed record SavePayGradeRequest(string Code, string Title, PayGradeCategory Category, int Level, decimal MonthlySalary, decimal PositionAllowance, bool IsActive = true);

/// <summary>Body of adding a holiday.</summary>
/// <param name="Date">The date.</param>
/// <param name="Name">The name.</param>
/// <param name="RepeatsYearly">True when the day comes back every year from <paramref name="Date"/> on.</param>
public sealed record AddHolidayRequest(DateOnly Date, string Name, bool RepeatsYearly = false);

/// <summary>Body of a lot's pay settings.</summary>
/// <param name="Region">Minimum-wage region 1 to 4.</param>
/// <param name="WeeklyRestDay">Weekly rest day (Sunday, Monday…).</param>
public sealed record SaveLotPayrollSettingRequest(int Region, DayOfWeek WeeklyRestDay);

/// <summary>Body of a salary profile.</summary>
/// <param name="ContractType">FullTime, PartTime, Probation or Seasonal.</param>
/// <param name="PayGradeId">Grade.</param>
/// <param name="HourlyRate">Hourly rate (part-time and seasonal only, otherwise 0).</param>
/// <param name="ResponsibilityAllowance">Monthly responsibility allowance.</param>
/// <param name="MealAllowance">Monthly meal allowance for a full month.</param>
/// <param name="Dependents">Registered dependants.</param>
/// <param name="LongTermContract">Contract of 3 months or more.</param>
/// <param name="EmploymentStartDate">First day of work.</param>
public sealed record SaveSalaryProfileRequest(
    ContractType ContractType,
    Guid PayGradeId,
    decimal HourlyRate,
    decimal ResponsibilityAllowance,
    decimal MealAllowance,
    int Dependents,
    bool LongTermContract,
    DateOnly EmploymentStartDate)
{
    /// <summary>
    /// The pay terms of the body.
    /// </summary>
    /// <returns>The terms.</returns>
    public SalaryTerms ToTerms() => new(ContractType, PayGradeId, HourlyRate, ResponsibilityAllowance, MealAllowance, Dependents, LongTermContract, EmploymentStartDate);
}

/// <summary>Body of creating a payroll period.</summary>
/// <param name="Year">Year.</param>
/// <param name="Month">Month 1 to 12.</param>
public sealed record CreatePayrollPeriodRequest(int Year, int Month);

/// <summary>Body of a payslip adjustment.</summary>
/// <param name="Bonus">Bonus.</param>
/// <param name="Advance">Advance taken back.</param>
/// <param name="Deduction">Damage deduction (at most 30% of the pay after insurance and tax).</param>
/// <param name="Note">Why.</param>
public sealed record AdjustPayslipRequest(decimal Bonus, decimal Advance, decimal Deduction, string? Note);

/// <summary>Body of marking a period paid.</summary>
/// <param name="PaidOn">Payment date.</param>
public sealed record MarkPayrollPaidRequest(DateOnly PaidOn);

/// <summary>Body of a manager's decision on a request.</summary>
/// <param name="Approve">True to approve, false to reject.</param>
/// <param name="Note">Note (required to reject).</param>
public sealed record ReviewStaffRequest(bool Approve, string? Note);

/// <summary>One replacement assignment provided when approving a leave request.</summary>
/// <param name="AssignmentId">The impacted shift assignment identifier.</param>
/// <param name="StaffUserId">The replacement staff member identifier.</param>
public sealed record LeaveReplacementRequest(Guid AssignmentId, Guid StaffUserId);

/// <summary>Body of a manager's decision on a leave request, optionally specifying shift replacements.</summary>
/// <param name="Approve">True to approve, false to reject.</param>
/// <param name="Note">Note (required to reject).</param>
/// <param name="Replacements">Optional shift replacements applied atomically when approving.</param>
public sealed record ReviewLeaveRequest(
    bool Approve,
    string? Note,
    IReadOnlyList<LeaveReplacementRequest>? Replacements = null);

/// <summary>Body of an overtime request.</summary>
/// <param name="AssignmentId">The shift it extends.</param>
/// <param name="StartsAt">Start of the overtime.</param>
/// <param name="EndsAt">End of the overtime.</param>
/// <param name="Reason">Why.</param>
public sealed record SubmitOvertimeRequest(Guid AssignmentId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason);

/// <summary>Body of a leave request.</summary>
/// <param name="Type">Annual, Marriage, ChildMarriage, Bereavement, Sick or Unpaid.</param>
/// <param name="FromDate">First day.</param>
/// <param name="ToDate">Last day.</param>
/// <param name="Reason">Why.</param>
public sealed record SubmitLeaveRequest(LeaveType Type, DateOnly FromDate, DateOnly ToDate, string Reason);

/// <summary>Body of a shift swap request.</summary>
/// <param name="AssignmentId">The caller's shift.</param>
/// <param name="ColleagueId">The colleague.</param>
/// <param name="ColleagueAssignmentId">The colleague's shift taken in return; null to just hand over.</param>
/// <param name="Message">Message.</param>
public sealed record CreateShiftSwapRequest(Guid AssignmentId, Guid ColleagueId, Guid? ColleagueAssignmentId, string? Message);
