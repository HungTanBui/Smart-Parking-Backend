using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Interfaces;

/// <summary>Storage of the payroll setup (rules, grades, profiles, lot settings, holidays) and of payroll periods.</summary>
public interface IPayrollRepository
{
    /// <summary>Lists every rule set, newest first.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The rule sets.</returns>
    Task<IReadOnlyList<PayrollRuleSet>> GetRuleSetsAsync(CancellationToken ct = default);

    /// <summary>Gets the rule set in force on a date.</summary>
    /// <param name="date">The date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The latest rule set starting on or before the date, or null.</returns>
    Task<PayrollRuleSet?> GetRuleSetInForceAsync(DateOnly date, CancellationToken ct = default);

    /// <summary>Gets a rule set by id.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The rule set, or null.</returns>
    Task<PayrollRuleSet?> GetRuleSetAsync(Guid id, CancellationToken ct = default);

    /// <summary>Tells whether a rule set starts on a date.</summary>
    /// <param name="effectiveFrom">The date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when one does.</returns>
    Task<bool> RuleSetStartsOnAsync(DateOnly effectiveFrom, CancellationToken ct = default);

    /// <summary>Adds a rule set.</summary>
    /// <param name="ruleSet">The rule set.</param>
    void Add(PayrollRuleSet ruleSet);

    /// <summary>Lists a lot's pay grades (or the starting scale) by category and level.</summary>
    /// <param name="parkingLotId">The lot; null for the starting scale copied to new lots.</param>
    /// <param name="includeInactive">Whether to include inactive grades.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The grades.</returns>
    Task<IReadOnlyList<PayGrade>> GetGradesAsync(Guid? parkingLotId, bool includeInactive, CancellationToken ct = default);

    /// <summary>Gets a grade by id.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The grade, or null.</returns>
    Task<PayGrade?> GetGradeAsync(Guid id, CancellationToken ct = default);

    /// <summary>Tells whether another grade of the lot uses a code.</summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="code">The code (upper case).</param>
    /// <param name="exceptId">The grade being edited, if any.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when taken.</returns>
    Task<bool> GradeCodeTakenAsync(Guid parkingLotId, string code, Guid? exceptId, CancellationToken ct = default);

    /// <summary>Tells whether a lot has its own pay scale yet.</summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when the lot has at least one grade.</returns>
    Task<bool> LotHasGradesAsync(Guid parkingLotId, CancellationToken ct = default);

    /// <summary>Adds a grade.</summary>
    /// <param name="grade">The grade.</param>
    void Add(PayGrade grade);

    /// <summary>Gets a person's salary profile with its grade.</summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The profile, or null.</returns>
    Task<SalaryProfile?> GetProfileAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>Gets the salary profiles of some people, with their grades.</summary>
    /// <param name="staffUserIds">The people.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The profiles found.</returns>
    Task<IReadOnlyList<SalaryProfile>> GetProfilesAsync(IReadOnlyCollection<Guid> staffUserIds, CancellationToken ct = default);

    /// <summary>Adds a salary profile.</summary>
    /// <param name="profile">The profile.</param>
    void Add(SalaryProfile profile);

    /// <summary>Gets the pay settings of a lot.</summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The settings, or null when never set.</returns>
    Task<LotPayrollSetting?> GetLotSettingAsync(Guid parkingLotId, CancellationToken ct = default);

    /// <summary>Adds lot settings.</summary>
    /// <param name="setting">The settings.</param>
    void Add(LotPayrollSetting setting);

    /// <summary>
    /// Lists the paid days off of a date range, by date: the public holidays, plus a lot's own days off when a lot is
    /// given. A yearly day appears once for each year of the range from its first year on.
    /// </summary>
    /// <param name="from">First date.</param>
    /// <param name="to">Last date.</param>
    /// <param name="parkingLotId">The lot whose own days off to include; null for public holidays only.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The days off with the date each falls on.</returns>
    Task<IReadOnlyList<HolidayOn>> GetHolidaysAsync(DateOnly from, DateOnly to, Guid? parkingLotId, CancellationToken ct = default);

    /// <summary>Gets a holiday by id.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The holiday, or null.</returns>
    Task<PublicHoliday?> GetHolidayAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Tells whether a new day off would fall on a public holiday, or on one of the lot's own days off when a lot is
    /// given, in some year (yearly days included).
    /// </summary>
    /// <param name="date">The date of the new day (its first year when yearly).</param>
    /// <param name="repeatsYearly">Whether the new day repeats every year.</param>
    /// <param name="parkingLotId">The lot; null to check the public holidays only.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when it would.</returns>
    Task<bool> HolidayExistsAsync(DateOnly date, bool repeatsYearly, Guid? parkingLotId, CancellationToken ct = default);

    /// <summary>Adds a holiday.</summary>
    /// <param name="holiday">The holiday.</param>
    void Add(PublicHoliday holiday);

    /// <summary>Deletes a holiday.</summary>
    /// <param name="holiday">The holiday.</param>
    void Remove(PublicHoliday holiday);

    /// <summary>Gets a period with its payslips and lines.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The period, or null.</returns>
    Task<PayrollPeriod?> GetPeriodAsync(Guid id, CancellationToken ct = default);

    /// <summary>Tells whether a lot already has a period for a month.</summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="year">The year.</param>
    /// <param name="month">The month.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when it has.</returns>
    Task<bool> PeriodExistsAsync(Guid parkingLotId, int year, int month, CancellationToken ct = default);

    /// <summary>Lists periods without payslips, newest month first.</summary>
    /// <param name="parkingLotId">Only this lot; every lot when null (admin overview).</param>
    /// <param name="status">Only this state, if given.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The periods.</returns>
    Task<IReadOnlyList<PayrollPeriod>> GetPeriodsAsync(Guid? parkingLotId, PayrollPeriodStatus? status, CancellationToken ct = default);

    /// <summary>Adds a period (with its payslips).</summary>
    /// <param name="period">The period.</param>
    void Add(PayrollPeriod period);

    /// <summary>Lists a person's payslips of finalized or paid periods, newest first, with their periods.</summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The payslips with their periods.</returns>
    Task<IReadOnlyList<(Payslip Payslip, PayrollPeriod Period)>> GetReleasedPayslipsAsync(Guid staffUserId, CancellationToken ct = default);
}

/// <summary>Storage of staff requests: overtime, leave and shift swaps.</summary>
public interface IStaffRequestRepository
{
    /// <summary>Adds an overtime request.</summary>
    /// <param name="request">The request.</param>
    void Add(OvertimeRequest request);

    /// <summary>Gets an overtime request.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The request, or null.</returns>
    Task<OvertimeRequest?> GetOvertimeAsync(Guid id, CancellationToken ct = default);

    /// <summary>Lists the overtime requests of a lot, newest first.</summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="status">Only this state, if given.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<OvertimeRequest>> GetOvertimeByLotAsync(Guid parkingLotId, OvertimeStatus? status, CancellationToken ct = default);

    /// <summary>Lists a person's overtime requests, newest first.</summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<OvertimeRequest>> GetOvertimeOfStaffAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>Lists the pending and approved overtime requests of a shift.</summary>
    /// <param name="assignmentId">The shift.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<OvertimeRequest>> GetOpenOvertimeOfAssignmentAsync(Guid assignmentId, CancellationToken ct = default);

    /// <summary>Sums a person's approved overtime minutes over work dates.</summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="from">First work date.</param>
    /// <param name="to">Last work date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The minutes.</returns>
    Task<int> GetApprovedOvertimeMinutesAsync(Guid staffUserId, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Lists the approved overtime of a lot over work dates.</summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="from">First work date.</param>
    /// <param name="to">Last work date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<OvertimeRequest>> GetApprovedOvertimeByLotAsync(Guid parkingLotId, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Adds a leave request.</summary>
    /// <param name="request">The request.</param>
    void Add(LeaveRequest request);

    /// <summary>Gets a leave request.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The request, or null.</returns>
    Task<LeaveRequest?> GetLeaveAsync(Guid id, CancellationToken ct = default);

    /// <summary>Lists the leave requests of a lot, newest first.</summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="status">Only this state, if given.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<LeaveRequest>> GetLeaveByLotAsync(Guid parkingLotId, RequestStatus? status, CancellationToken ct = default);

    /// <summary>Lists a person's leave requests, newest first.</summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<LeaveRequest>> GetLeaveOfStaffAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>Lists a person's pending and approved leave touching a date range.</summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="from">First date.</param>
    /// <param name="to">Last date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<LeaveRequest>> GetOpenLeaveOverlappingAsync(Guid staffUserId, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Lists the approved leave of some people touching a date range.</summary>
    /// <param name="staffUserIds">The people.</param>
    /// <param name="from">First date.</param>
    /// <param name="to">Last date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<LeaveRequest>> GetApprovedLeaveAsync(IReadOnlyCollection<Guid> staffUserIds, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Adds a shift swap request.</summary>
    /// <param name="request">The request.</param>
    void Add(ShiftSwapRequest request);

    /// <summary>Gets a shift swap request.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The request, or null.</returns>
    Task<ShiftSwapRequest?> GetSwapAsync(Guid id, CancellationToken ct = default);

    /// <summary>Lists the swap requests of a lot, newest first.</summary>
    /// <param name="parkingLotId">The lot.</param>
    /// <param name="status">Only this state, if given.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<ShiftSwapRequest>> GetSwapsByLotAsync(Guid parkingLotId, RequestStatus? status, CancellationToken ct = default);

    /// <summary>Lists the swap requests a person sent or received, newest first.</summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<ShiftSwapRequest>> GetSwapsOfStaffAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>Tells whether a shift is already in a swap waiting for an answer or a decision.</summary>
    /// <param name="assignmentId">The shift.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when it is.</returns>
    Task<bool> AssignmentInOpenSwapAsync(Guid assignmentId, CancellationToken ct = default);
}
