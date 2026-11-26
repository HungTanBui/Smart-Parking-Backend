using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Application.Features.Payroll;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Tests.Infrastructure;
using SmartParking.Workforce.Tests.Shifts;

namespace SmartParking.Workforce.Tests.Payroll;

/// <summary>Shared arrangement of the payroll API tests.</summary>
public abstract class PayrollApiTestBase : WorkforceApiTestBase
{
    /// <summary>15 Nov 2026, 10:00 in Vietnam: October is over, November is not.</summary>
    protected static readonly DateTimeOffset MidNovember = new(2026, 11, 15, 3, 0, 0, TimeSpan.Zero);

    /// <summary>Admin payroll routes.</summary>
    protected const string AdminBase = "/api/v1/admin/payroll";

    /// <summary>
    /// Creates the test base.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    protected PayrollApiTestBase(WorkforceApiFactory factory) : base(factory) { }

    /// <summary>
    /// The manager payroll routes of a lot.
    /// </summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="suffix">The rest of the path.</param>
    /// <returns>The URL.</returns>
    protected static string LotPayroll(Guid lotId, string suffix) => $"{ManagerBase}/{lotId}/payroll/{suffix}";

    /// <summary>
    /// Gets a seeded grade.
    /// </summary>
    /// <param name="code">The grade code.</param>
    /// <returns>The grade id.</returns>
    protected Task<Guid> GradeAsync(string code) =>
        Factory.WithDbAsync(db => db.PayGrades.Where(g => g.ParkingLotId == null && g.Code == code).Select(g => g.Id).SingleAsync());

    /// <summary>
    /// A grade of a lot's own scale, read through the manager's API (the lot gets the starting scale on first use).
    /// </summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="manager">Its manager.</param>
    /// <param name="code">The grade code.</param>
    /// <returns>The grade id.</returns>
    protected async Task<Guid> LotGradeAsync(Guid lotId, TestUser manager, string code) =>
        (await GetAsync<List<LotGradeView>>(LotPayroll(lotId, "grades?includeInactive=true"), manager)).Data!.Single(g => g.Code == code).Id;

    /// <summary>A grade as the manager's API returns it.</summary>
    /// <param name="Id">Identifier.</param>
    /// <param name="Code">Code.</param>
    internal sealed record LotGradeView(Guid Id, string Code);

    /// <summary>
    /// Saves a salary profile directly.
    /// </summary>
    /// <param name="staffId">The person.</param>
    /// <param name="terms">The terms.</param>
    /// <returns>A task.</returns>
    protected Task AddProfileAsync(Guid staffId, SalaryTerms terms) => Factory.WithDbAsync(async db =>
    {
        db.SalaryProfiles.Add(SalaryProfile.Create(staffId, terms, Guid.NewGuid(), DateTimeOffset.UtcNow));
        return await db.SaveChangesAsync();
    });

    /// <summary>
    /// A manager's lot with a staff member on duty.
    /// </summary>
    /// <param name="staffName">The staff member's name.</param>
    /// <returns>The manager, the lot and the staff member.</returns>
    protected async Task<(TestUser Manager, ParkingLotData Lot, TestUser Staff)> LotWithStaffAsync(string? staffName = null)
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewUser("Staff");
        Factory.StaffDirectory.Add(staff.UserId, staffName ?? $"Nhân viên {Tag()}");
        Factory.Lots.PutStaff(staff.UserId, lot.Id);
        return (manager, lot, staff);
    }

    /// <summary>
    /// Runs an action with the clock at <see cref="MidNovember"/>.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>A task.</returns>
    protected async Task InMidNovemberAsync(Func<Task> action)
    {
        Factory.Clock.Set(MidNovember);
        try
        {
            await action();
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }
}

/// <summary>Monthly payroll of a lot and of the managers, from creation to payment.</summary>
[Collection(WorkforceApiCollection.Name)]
public class PayrollPeriodApiTests : PayrollApiTestBase
{
    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public PayrollPeriodApiTests(WorkforceApiFactory factory) : base(factory) { }

    /// <summary>
    /// October 2026 of one staff member: 20 weekday shifts, a Sunday shift, 1 h approved overtime and 2 days of
    /// annual leave. 27 working days, 8,100,000 a month, so 37,500 an hour.
    /// </summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="staffId">The staff member.</param>
    /// <param name="managerId">The manager.</param>
    /// <returns>A task.</returns>
    private Task ArrangeOctoberAsync(Guid lotId, Guid staffId, Guid managerId) => Factory.WithDbAsync(async db =>
    {
        var shift = Shift.Create(lotId, $"Ca {Tag()}", new TimeOnly(8, 0), new TimeOnly(16, 0), 60,
            ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), DateTimeOffset.UtcNow);
        db.Shifts.Add(shift);
        var weekdays = Enumerable.Range(1, 23).Select(d => new DateOnly(2026, 10, d)).Where(d => d.DayOfWeek != DayOfWeek.Sunday).ToList();
        weekdays.Should().HaveCount(20);
        foreach (var date in weekdays.Append(new DateOnly(2026, 10, 25)))
        {
            var a = ShiftAssignment.Create(shift, staffId, date, ShiftTestData.Position(shift), null, managerId, DateTimeOffset.UtcNow);
            db.ShiftAssignments.Add(a);
            var att = Attendance.Create(a.Id, lotId, staffId, a.StartsAt);
            var stayedLate = date.Day == 23;
            att.ClockIn(a.StartsAt, 10.7722m, 106.6988m, 0, false, FaceCheck.Matched, 0.9);
            att.ClockOut(stayedLate ? a.EndsAt.AddHours(1) : a.EndsAt, 10.7722m, 106.6988m, 0, false, FaceCheck.Matched, 0.9);
            db.Attendances.Add(att);
            if (stayedLate)
            {
                var ot = OvertimeRequest.Create(a, a.EndsAt, a.EndsAt.AddHours(1), "Bàn giao ca muộn", DateTimeOffset.UtcNow);
                ot.Approve(managerId, DateTimeOffset.UtcNow, null);
                db.OvertimeRequests.Add(ot);
            }
        }

        var leave = LeaveRequest.Create(staffId, lotId, LeaveType.Annual, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 27), 2, "Nghỉ phép năm", DateTimeOffset.UtcNow);
        leave.Approve(managerId, DateTimeOffset.UtcNow, null);
        db.LeaveRequests.Add(leave);
        return await db.SaveChangesAsync();
    });

    /// <summary>
    /// Locks October at the lot.
    /// </summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="managerId">The manager.</param>
    /// <returns>A task.</returns>
    private Task LockOctoberAsync(Guid lotId, Guid managerId) => Factory.WithDbAsync(async db =>
    {
        db.AttendancePeriodLocks.Add(AttendancePeriodLock.Create(lotId, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), managerId, DateTimeOffset.UtcNow));
        return await db.SaveChangesAsync();
    });

    [Fact]
    public async Task LotPayroll_FromLockedAttendance_ThroughApprovalToPayment()
    {
        var (manager, lot, staff) = await LotWithStaffAsync("Nguyễn Văn Lương");
        var noProfile = Guid.NewGuid();
        Factory.Lots.PutStaff(noProfile, lot.Id);
        Factory.StaffDirectory.Add(noProfile, "Chưa Có Hồ Sơ");
        await AddProfileAsync(staff.UserId, new SalaryTerms(ContractType.FullTime, await GradeAsync("STAFF-3"), 0, 500_000, 730_000, 0, true, new DateOnly(2025, 1, 1)));
        await ArrangeOctoberAsync(lot.Id, staff.UserId, manager.UserId);
        var admin = NewAdmin();

        await InMidNovemberAsync(async () =>
        {
            var october = new { year = 2026, month = 10 };
            var notLocked = await PostAsync<object>(LotPayroll(lot.Id, "periods"), october, manager);
            notLocked.Status.Should().Be(HttpStatusCode.BadRequest, notLocked.Body);
            notLocked.ErrorCode.Should().Be(PayrollMessages.PeriodNotLockedCode);

            var november = await PostAsync<object>(LotPayroll(lot.Id, "periods"), new { year = 2026, month = 11 }, manager);
            november.ErrorCode.Should().Be(PayrollMessages.PeriodNotOverCode);

            await LockOctoberAsync(lot.Id, manager.UserId);
            var created = await PostAsync<PeriodView>(LotPayroll(lot.Id, "periods"), october, manager);
            created.Status.Should().Be(HttpStatusCode.Created, created.Body);
            var period = created.Data!;
            period.Period.Status.Should().Be("Draft");
            period.Period.StandardDays.Should().Be(27);
            period.MissingProfiles.Select(m => m.StaffUserId).Should().Equal(noProfile);
            var row = period.Payslips.Single();
            row.StaffName.Should().Be("Nguyễn Văn Lương");
            row.PaidDays.Should().Be(22); // 20 days worked + 2 days of annual leave
            row.PremiumHours.Should().Be(8); // the Sunday shift (7 h paid) + 1 h overtime

            var slip = await GetAsync<SlipView>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/payslips/{row.Id}"), manager);
            slip.Status.Should().Be(HttpStatusCode.OK, slip.Body);
            Amount(slip.Data!, "BASE").Should().Be(6_192_593); // 7,600,000 / 27 × 22
            Amount(slip.Data!, "WORK_REST").Should().Be(525_000); // 7 h × 37,500 × 200%
            Amount(slip.Data!, "OT_NORMAL").Should().Be(56_250); // 1 h × 37,500 × 150%
            Amount(slip.Data!, "BHXH").Should().Be(648_000); // 8% of the 8,100,000 contract salary

            (await PostAsync<object>(LotPayroll(lot.Id, "periods"), october, manager)).ErrorCode.Should().Be(PayrollMessages.PeriodExistsCode);

            var tooMuch = await PutAsync<object>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/payslips/{row.Id}/adjustments"),
                new { bonus = 0, advance = 0, deduction = 5_000_000, note = "Làm hỏng barrier" }, manager);
            tooMuch.ErrorCode.Should().Be(PayrollMessages.DeductionTooHighCode);
            var adjusted = await PutAsync<PeriodView>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/payslips/{row.Id}/adjustments"),
                new { bonus = 1_000_000, advance = 200_000, deduction = 100_000, note = "Thưởng chuyên cần" }, manager);
            adjusted.Status.Should().Be(HttpStatusCode.OK, adjusted.Body);
            adjusted.Data!.Payslips.Single().Bonus.Should().Be(1_000_000);
            var recalculated = await PostAsync<PeriodView>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/recalculate"), null, manager);
            recalculated.Data!.Payslips.Single().Bonus.Should().Be(1_000_000); // adjustments survive a recalculation
            var newRowId = recalculated.Data.Payslips.Single().Id;

            (await GetAsync<List<SlipView>>("/api/v1/staff/payslips", staff)).Data.Should().BeEmpty(); // drafts stay hidden

            // The lot's manager runs the whole workflow; the admin only looks
            var approved = await PostAsync<SummaryView>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/approve"), null, manager);
            approved.Status.Should().Be(HttpStatusCode.OK, approved.Body);
            approved.Data!.Status.Should().Be("Approved");
            (await PutAsync<object>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/payslips/{newRowId}/adjustments"),
                new { bonus = 0, advance = 0, deduction = 0 }, manager)).ErrorCode.Should().Be(PayrollMessages.PeriodStateCode);
            (await PostAsync<object>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/recalculate"), null, manager)).ErrorCode.Should().Be(PayrollMessages.PeriodStateCode);
            (await PostAsync<SummaryView>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/reopen"), null, manager)).Data!.Status.Should().Be("Draft");
            (await PostAsync<SummaryView>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/approve"), null, manager)).Data!.Status.Should().Be("Approved");
            (await PostAsync<SummaryView>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/finalize"), null, manager)).Data!.Status.Should().Be("Finalized");

            var mine = await GetAsync<List<SlipView>>("/api/v1/staff/payslips", staff);
            mine.Data.Should().ContainSingle();
            mine.Data![0].Month.Should().Be(10);
            mine.Data[0].Lines.Should().Contain(l => l.Code == "BONUS" && l.Amount == 1_000_000);

            var paid = await PostAsync<SummaryView>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/mark-paid"), new { paidOn = "2026-11-05" }, manager);
            paid.Data!.Status.Should().Be("Paid");
            paid.Data.PaidOn.Should().Be("2026-11-05");
            (await PostAsync<object>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/reopen"), null, manager)).ErrorCode.Should().Be(PayrollMessages.PeriodStateCode);

            var csv = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, LotPayroll(lot.Id, $"periods/{period.Period.Id}/export.csv"))
            {
                Headers = { Authorization = new("Bearer", manager.Token) }
            });
            csv.StatusCode.Should().Be(HttpStatusCode.OK);
            var text = await csv.Content.ReadAsStringAsync();
            text.Should().Contain("Họ tên").And.Contain("Nguyễn Văn Lương").And.Contain("Tổng cộng");

            var list = await GetAsync<List<SummaryView>>(LotPayroll(lot.Id, "periods"), manager);
            list.Data!.Select(p => p.Id).Should().Equal(period.Period.Id);

            // Payroll is the lot's business: the admin has no route to read it
            (await GetAsync<object>($"{AdminBase}/periods?lotId={lot.Id}", admin)).Status.Should().Be(HttpStatusCode.NotFound);
            (await GetAsync<object>($"{AdminBase}/periods/{period.Period.Id}", admin)).Status.Should().Be(HttpStatusCode.NotFound);
            (await GetAsync<object>($"{AdminBase}/periods/{period.Period.Id}/export.csv", admin)).Status.Should().Be(HttpStatusCode.NotFound);
        });
    }

    [Fact]
    public async Task Admin_CannotChangeALotsPayroll_NorItsScaleOrSettings()
    {
        var admin = NewAdmin();
        var id = Guid.NewGuid();

        foreach (var step in new[] { "approve", "reopen", "finalize", "mark-paid", "recalculate" })
        {
            (await PostAsync<object>($"{AdminBase}/periods/{id}/{step}", new { paidOn = "2026-11-05" }, admin)).Status
                .Should().Be(HttpStatusCode.NotFound, step);
        }

        // No route creates a period or sets a profile for the admin any more (405 where a GET shares the path)
        (await PostAsync<object>($"{AdminBase}/periods/managers", new { year = 2026, month = 6 }, admin)).Status
            .Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        (await PutAsync<object>($"{AdminBase}/profiles/{Guid.NewGuid()}", new { }, admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>($"{AdminBase}/profiles/managers", admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>($"{AdminBase}/grades", admin)).Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>($"{AdminBase}/lot-settings/{Guid.NewGuid()}", admin)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task APeriodOfAnotherLot_IsNotFound_ThroughTheManagersOwnLot()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        await AddProfileAsync(staff.UserId, new SalaryTerms(ContractType.FullTime, await GradeAsync("STAFF-1"), 0, 0, 0, 0, true, new DateOnly(2025, 1, 1)));
        await LockOctoberAsync(lot.Id, manager.UserId);
        var (otherManager, otherLot, _) = await LotWithStaffAsync();

        await InMidNovemberAsync(async () =>
        {
            var created = await PostAsync<PeriodView>(LotPayroll(lot.Id, "periods"), new { year = 2026, month = 10 }, manager);
            created.Status.Should().Be(HttpStatusCode.Created, created.Body);
            var id = created.Data!.Period.Id;

            (await GetAsync<object>(LotPayroll(otherLot.Id, $"periods/{id}"), otherManager)).ErrorCode.Should().Be(PayrollMessages.PeriodNotFoundCode);
            (await GetAsync<object>(LotPayroll(lot.Id, $"periods/{id}"), otherManager)).Status.Should().Be(HttpStatusCode.NotFound);
            (await GetAsync<object>(LotPayroll(lot.Id, $"periods/{id}/payslips/{Guid.NewGuid()}"), manager)).ErrorCode.Should().Be(PayrollMessages.PayslipNotFoundCode);
            (await PutAsync<object>(LotPayroll(lot.Id, $"periods/{id}/payslips/{Guid.NewGuid()}/adjustments"),
                new { bonus = 0, advance = 0, deduction = 0 }, manager)).ErrorCode.Should().Be(PayrollMessages.PayslipNotFoundCode);
            (await PostAsync<object>(LotPayroll(lot.Id, $"periods/{id}/mark-paid"), new { }, manager)).Status.Should().Be(HttpStatusCode.BadRequest); // needs a date
            // Another lot's manager cannot move this period, even through their own lot
            (await PostAsync<object>(LotPayroll(otherLot.Id, $"periods/{id}/approve"), null, otherManager)).ErrorCode.Should().Be(PayrollMessages.PeriodNotFoundCode);
            (await PostAsync<object>(LotPayroll(lot.Id, $"periods/{id}/approve"), null, otherManager)).Status.Should().Be(HttpStatusCode.NotFound);
            (await GetAsync<PeriodView>(LotPayroll(lot.Id, $"periods/{id}"), manager)).Data!.Period.Status.Should().Be("Draft");
        });
    }

    [Fact]
    public async Task PayrollRoutes_AreOnlyForTheirRoles()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();

        (await GetAsync<object>($"{AdminBase}/rule-sets", manager)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<object>(LotPayroll(lot.Id, "periods"), staff)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync<object>("/api/v1/staff/payslips", manager)).Status.Should().Be(HttpStatusCode.Forbidden);
    }

    private static decimal Amount(SlipView slip, string code) => slip.Lines.Single(l => l.Code == code).Amount;

    internal sealed record SummaryView(Guid Id, Guid? ParkingLotId, int Year, int Month, string Status, int StandardDays, string? PaidOn);

    internal sealed record RowView(Guid Id, Guid StaffUserId, string StaffName, decimal PaidDays, decimal PremiumHours, decimal Gross, decimal Bonus, decimal Net);

    internal sealed record MissingView(Guid StaffUserId, string? FullName);

    internal sealed record PeriodView(SummaryView Period, List<RowView> Payslips, List<MissingView> MissingProfiles);

    internal sealed record LineView(string Code, string Group, decimal Amount);

    internal sealed record SlipView(int Year, int Month, List<LineView> Lines);

    internal sealed record ProfileView(Guid StaffUserId, string ContractType, string GradeTitle);
}

/// <summary>Payroll setup: rules, grades, holidays, lot settings and salary profiles.</summary>
[Collection(WorkforceApiCollection.Name)]
public class PayrollSetupApiTests : PayrollApiTestBase
{
    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public PayrollSetupApiTests(WorkforceApiFactory factory) : base(factory) { }

    private static object Profile(Guid gradeId, string contract = "FullTime", decimal hourly = 0) => new
    {
        contractType = contract, payGradeId = gradeId, hourlyRate = hourly, responsibilityAllowance = 0, mealAllowance = 730_000,
        dependents = 0, longTermContract = true, employmentStartDate = "2025-06-01"
    };

    [Fact]
    public async Task RuleSets_AreListed_AndANewOneMustBeLawfulAndOnANewDate()
    {
        var admin = NewAdmin();
        var values = Domain.Services.PayrollDefaults.Values(new DateOnly(2030, 1, 1), 2_800_000, "Giả định 2030");

        var list = await GetAsync<List<RuleView>>($"{AdminBase}/rule-sets", admin);
        var added = await PostAsync<RuleView>($"{AdminBase}/rule-sets", values, admin);
        var again = await PostAsync<object>($"{AdminBase}/rule-sets", values, admin);
        var unlawful = await PostAsync<object>($"{AdminBase}/rule-sets", values with { EffectiveFrom = new DateOnly(2031, 1, 1), ProbationRate = 0.7m }, admin);

        list.Data!.Select(r => r.Values.EffectiveFrom).Should().Contain([new DateOnly(2026, 1, 1), new DateOnly(2026, 7, 1)]);
        added.Status.Should().Be(HttpStatusCode.Created, added.Body);
        added.Data!.Values.ReferenceWage.Should().Be(2_800_000);
        again.ErrorCode.Should().Be(PayrollMessages.RuleSetExistsCode);
        unlawful.ErrorCode.Should().Be("PAYROLL_RULES_INVALID");
    }

    [Fact]
    public async Task LotScale_StartsFromTheStartingScale_AndItsManagerChangesIt()
    {
        var (manager, lot, _) = await LotWithStaffAsync();
        var (otherManager, otherLot, _) = await LotWithStaffAsync();
        var code = $"T-{Tag()}"[..12];
        var grades = LotPayroll(lot.Id, "grades");

        var first = await GetAsync<List<GradeView>>(grades, manager);
        var again = await GetAsync<List<GradeView>>(grades, manager);
        var created = await PostAsync<GradeView>(grades,
            new { code, title = "Bậc thử", category = "Staff", level = 4, monthlySalary = 4_000_000, positionAllowance = 0, isActive = false }, manager);
        var duplicate = await PostAsync<object>(grades,
            new { code, title = "Trùng", category = "Staff", level = 4, monthlySalary = 8_000_000, positionAllowance = 0 }, manager);
        var sameCodeElsewhere = await PostAsync<GradeView>(LotPayroll(otherLot.Id, "grades"),
            new { code, title = "Bãi khác", category = "Staff", level = 4, monthlySalary = 8_000_000, positionAllowance = 0 }, otherManager);
        var underMinimum = await PutAsync<object>($"{grades}/{created.Data!.Id}",
            new { code, title = "Bậc thử", category = "Staff", level = 4, monthlySalary = 4_000_000, positionAllowance = 0, isActive = true }, manager);
        var updated = await PutAsync<GradeView>($"{grades}/{created.Data.Id}",
            new { code, title = "Bậc thử 2", category = "ShiftLead", level = 3, monthlySalary = 9_500_000, positionAllowance = 500_000, isActive = true }, manager);
        var otherLotsGrade = await PutAsync<object>($"{grades}/{sameCodeElsewhere.Data!.Id}",
            new { code = "NEW-X", title = "x", category = "Staff", level = 1, monthlySalary = 6_000_000, positionAllowance = 0 }, manager);
        var invalid = await PostAsync<object>(grades, new { code = "", title = "", category = "Staff", level = 0, monthlySalary = 0, positionAllowance = -1 }, manager);
        var active = await GetAsync<List<GradeView>>(grades, manager);
        var all = await GetAsync<List<GradeView>>($"{grades}?includeInactive=true", manager);
        var lotIds = await Factory.WithDbAsync(db => db.PayGrades.Where(g => g.Code == "STAFF-1").Select(g => g.ParkingLotId).ToListAsync());

        first.Data!.Select(g => g.Code).Should().Equal("STAFF-1", "STAFF-2", "STAFF-3", "LEAD-1", "LEAD-2");
        again.Data!.Select(g => g.Id).Should().Equal(first.Data!.Select(g => g.Id), "the starting scale is copied once");
        first.Data!.Select(g => g.Id).Should().NotContain(await GradeAsync("STAFF-1"));
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        created.Data.IsActive.Should().BeFalse("an inactive grade may stay under the minimum");
        duplicate.ErrorCode.Should().Be(PayrollMessages.GradeCodeTakenCode);
        sameCodeElsewhere.Status.Should().Be(HttpStatusCode.Created, "codes are unique inside a lot only");
        underMinimum.ErrorCode.Should().Be(PayrollMessages.BelowMinimumWageCode);
        updated.Data!.Title.Should().Be("Bậc thử 2");
        updated.Data.Category.Should().Be("ShiftLead");
        otherLotsGrade.ErrorCode.Should().Be(PayrollMessages.GradeNotFoundCode);
        invalid.Status.Should().Be(HttpStatusCode.BadRequest);
        active.Data!.Should().Contain(g => g.Id == updated.Data.Id);
        all.Data!.Count.Should().BeGreaterThanOrEqualTo(active.Data.Count);
        lotIds.Should().Contain([null, lot.Id, otherLot.Id]);
    }

    [Fact]
    public async Task LotScale_MovesTheLotsProfilesOntoItsCopy()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        await AddProfileAsync(staff.UserId, new SalaryTerms(ContractType.FullTime, await GradeAsync("STAFF-2"), 0, 0, 0, 0, true, new DateOnly(2025, 1, 1)));

        var list = await GetAsync<List<StaffPayView>>(LotPayroll(lot.Id, "profiles"), manager);
        var lotStaff2 = await LotGradeAsync(lot.Id, manager, "STAFF-2");

        list.Data!.Single(s => s.StaffUserId == staff.UserId).Profile!.PayGradeId.Should().Be(lotStaff2);
    }

    [Fact]
    public async Task Holidays_CanBeAddedOncePerDate_AndDeleted()
    {
        var admin = NewAdmin();
        // June has no Vietnamese public holiday (solar or lunar), so the date never hits a seeded one; the day is random so a
        // holiday left behind by an interrupted earlier run against the same database does not block this one.
        var date = new DateOnly(2035, 6, 1).AddDays(Random.Shared.Next(0, 30));

        var added = await PostAsync<HolidayDto>($"{AdminBase}/holidays", new { date = date.ToString("yyyy-MM-dd"), name = "Ngày thử" }, admin);
        var again = await PostAsync<object>($"{AdminBase}/holidays", new { date = date.ToString("yyyy-MM-dd"), name = "Trùng" }, admin);
        var year = await GetAsync<List<HolidayDto>>($"{AdminBase}/holidays?year={date.Year}", admin);
        var deleted = await DeleteAsync<object>($"{AdminBase}/holidays/{added.Data!.Id}", admin);
        var gone = await DeleteAsync<object>($"{AdminBase}/holidays/{added.Data.Id}", admin);
        var badYear = await GetAsync<object>($"{AdminBase}/holidays?year=1990", admin);
        var y2026 = await GetAsync<List<HolidayDto>>($"{AdminBase}/holidays?year=2026", admin);
        var y2045 = await GetAsync<List<HolidayDto>>($"{AdminBase}/holidays?year=2045", admin);

        added.Status.Should().Be(HttpStatusCode.Created, added.Body);
        again.ErrorCode.Should().Be(PayrollMessages.HolidayExistsCode);
        year.Data!.Should().Contain(h => h.Id == added.Data.Id);
        deleted.Status.Should().Be(HttpStatusCode.NoContent);
        gone.ErrorCode.Should().Be(PayrollMessages.HolidayNotFoundCode);
        badYear.Status.Should().Be(HttpStatusCode.BadRequest);
        y2026.Data!.Should().HaveCount(12);
        y2026.Data!.Where(h => h.RepeatsYearly).Select(h => h.Date).Should().BeEquivalentTo("2026-01-01", "2026-04-30", "2026-05-01", "2026-09-02");
        y2045.Data!.Where(h => h.RepeatsYearly && !h.IsLotDay).Select(h => h.Date)
            .Should().Contain(new[] { "2045-01-01", "2045-04-30", "2045-05-01", "2045-09-02" }, "the fixed solar holidays repeat every year");
    }

    [Fact]
    public async Task LotDaysOff_AreAddedByTheManager_NextToThePublicHolidays()
    {
        var admin = NewAdmin();
        var (manager, lot, _) = await LotWithStaffAsync();
        var (otherManager, otherLot, _) = await LotWithStaffAsync();
        var day = new DateOnly(2036, 6, 1).AddDays(Random.Shared.Next(0, 150));
        var holidays = LotPayroll(lot.Id, "holidays");
        var national = (await GetAsync<List<HolidayDto>>($"{AdminBase}/holidays?year=2026", admin)).Data!.First();

        var added = await PostAsync<HolidayDto>(holidays, new { date = day.ToString("yyyy-MM-dd"), name = "Kỷ niệm thành lập bãi" }, manager);
        var twice = await PostAsync<object>(holidays, new { date = day.ToString("yyyy-MM-dd"), name = "Trùng" }, manager);
        var onAHoliday = await PostAsync<object>(holidays, new { date = national.Date, name = "Trùng lễ" }, manager);
        var mine = await GetAsync<List<HolidayDto>>($"{holidays}?year={day.Year}", manager);
        var withNational = await GetAsync<List<HolidayDto>>($"{holidays}?year=2026", manager);
        var theirs = await GetAsync<List<HolidayDto>>($"{LotPayroll(otherLot.Id, "holidays")}?year={day.Year}", otherManager);
        var adminView = await GetAsync<List<HolidayDto>>($"{AdminBase}/holidays?year={day.Year}", admin);
        var removeNational = await DeleteAsync<object>($"{holidays}/{national.Id}", manager);
        var removeByOther = await DeleteAsync<object>($"{LotPayroll(otherLot.Id, "holidays")}/{added.Data!.Id}", otherManager);
        var removeByAdmin = await DeleteAsync<object>($"{AdminBase}/holidays/{added.Data.Id}", admin);
        var removed = await DeleteAsync<object>($"{holidays}/{added.Data.Id}", manager);

        added.Status.Should().Be(HttpStatusCode.Created, added.Body);
        added.Data.IsLotDay.Should().BeTrue();
        twice.ErrorCode.Should().Be(PayrollMessages.HolidayExistsCode);
        onAHoliday.ErrorCode.Should().Be(PayrollMessages.HolidayExistsCode);
        mine.Data!.Should().ContainSingle(h => h.Id == added.Data.Id);
        withNational.Data!.Should().HaveCount(12).And.OnlyContain(h => !h.IsLotDay);
        theirs.Data!.Should().NotContain(h => h.Id == added.Data.Id);
        adminView.Data!.Should().NotContain(h => h.Id == added.Data.Id);
        removeNational.ErrorCode.Should().Be(PayrollMessages.HolidayNotFoundCode);
        removeByOther.ErrorCode.Should().Be(PayrollMessages.HolidayNotFoundCode);
        removeByAdmin.ErrorCode.Should().Be(PayrollMessages.HolidayNotFoundCode);
        removed.Status.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task YearlyLotDayOff_ShowsEveryYearFromItsFirstYear_AndBlocksTheSameDayLater()
    {
        var (manager, lot, _) = await LotWithStaffAsync();
        var holidays = LotPayroll(lot.Id, "holidays");

        var added = await PostAsync<HolidayDto>(holidays, new { date = "2037-03-15", name = "Thành lập bãi", repeatsYearly = true }, manager);
        var before = await GetAsync<List<HolidayDto>>($"{holidays}?year=2036", manager);
        var later = await GetAsync<List<HolidayDto>>($"{holidays}?year=2040", manager);
        var onceLater = await PostAsync<object>(holidays, new { date = "2041-03-15", name = "Trùng" }, manager);
        var onceBefore = await PostAsync<HolidayDto>(holidays, new { date = "2036-03-15", name = "Trước đó" }, manager);
        var leapDay = await PostAsync<object>(holidays, new { date = "2036-02-29", name = "Nhuận", repeatsYearly = true }, manager);
        var removed = await DeleteAsync<object>($"{holidays}/{added.Data!.Id}", manager);
        var afterRemove = await GetAsync<List<HolidayDto>>($"{holidays}?year=2040", manager);

        added.Status.Should().Be(HttpStatusCode.Created, added.Body);
        added.Data.Should().Match<HolidayDto>(h => h.RepeatsYearly && h.FirstYear == 2037 && h.Date == "2037-03-15");
        before.Data!.Should().NotContain(h => h.Id == added.Data.Id);
        later.Data!.Should().ContainSingle(h => h.Id == added.Data.Id)
            .Which.Should().Match<HolidayDto>(h => h.Date == "2040-03-15" && h.RepeatsYearly && h.IsLotDay && h.FirstYear == 2037);
        onceLater.ErrorCode.Should().Be(PayrollMessages.HolidayExistsCode);
        onceBefore.Status.Should().Be(HttpStatusCode.Created, "the yearly day only starts in 2037");
        onceBefore.Data!.RepeatsYearly.Should().BeFalse();
        leapDay.Status.Should().Be(HttpStatusCode.BadRequest);
        leapDay.Body.Should().Contain(PayrollMessages.YearlyLeapDay);
        removed.Status.Should().Be(HttpStatusCode.NoContent);
        afterRemove.Data!.Should().NotContain(h => h.Id == added.Data.Id);
    }

    [Fact]
    public async Task LotSettings_DefaultToRegionOne_AreSetByTheManager_WhoIsRecorded()
    {
        var (manager, lot, _) = await LotWithStaffAsync();
        Factory.StaffDirectory.Add(manager.UserId, "Quản lý Vùng");
        var settings = LotPayroll(lot.Id, "settings");

        var before = await GetAsync<SettingView>(settings, manager);
        var saved = await PutAsync<SettingView>(settings, new { region = 3, weeklyRestDay = "Monday" }, manager);
        var resaved = await PutAsync<SettingView>(settings, new { region = 2, weeklyRestDay = "Sunday" }, manager);
        var after = await GetAsync<SettingView>(settings, manager);
        var invalid = await PutAsync<object>(settings, new { region = 5, weeklyRestDay = "Sunday" }, manager);

        (before.Data!.Region, before.Data.WeeklyRestDay, before.Data.IsDefault, before.Data.UpdatedBy).Should().Be((1, "Sunday", true, (Guid?)null));
        saved.Data!.Region.Should().Be(3);
        resaved.Data!.Region.Should().Be(2);
        (after.Data!.Region, after.Data.IsDefault, after.Data.UpdatedBy, after.Data.UpdatedByName).Should().Be((2, false, manager.UserId, "Quản lý Vùng"));
        after.Data.UpdatedAt.Should().NotBeNull();
        invalid.Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ManagerProfiles_OnlyForTheLotsStaff_AndNotUnderTheMinimumWage()
    {
        var (manager, lot, staff) = await LotWithStaffAsync("Trần Thị Hồ Sơ");
        var staff1 = await LotGradeAsync(lot.Id, manager, "STAFF-1");
        var url = LotPayroll(lot.Id, $"profiles/{staff.UserId}");

        var notOnLot = await PutAsync<object>(LotPayroll(lot.Id, $"profiles/{Guid.NewGuid()}"), Profile(staff1), manager);
        var unknownGrade = await PutAsync<object>(url, Profile(Guid.NewGuid()), manager);
        var startingScale = await PutAsync<object>(url, Profile(await GradeAsync("STAFF-1")), manager);
        var tooLowHourly = await PutAsync<object>(url, Profile(staff1, "PartTime", 20_000), manager); // region I minimum is 25,500
        var hourlyOnMonthly = await PutAsync<object>(url, Profile(staff1, "FullTime", 30_000), manager);
        var noHourly = await PutAsync<object>(url, Profile(staff1, "Seasonal"), manager);
        var before = await GetAsync<List<StaffPayView>>(LotPayroll(lot.Id, "profiles"), manager);
        var created = await PutAsync<ProfileView>(url, Profile(staff1), manager);
        var updated = await PutAsync<ProfileView>(url, Profile(staff1, "PartTime", 30_000), manager);
        var after = await GetAsync<List<StaffPayView>>(LotPayroll(lot.Id, "profiles"), manager);
        var grades = await GetAsync<List<GradeView>>(LotPayroll(lot.Id, "grades"), manager);

        notOnLot.ErrorCode.Should().Be(PayrollMessages.StaffNotOnLotCode);
        unknownGrade.ErrorCode.Should().Be(PayrollMessages.GradeNotFoundCode);
        startingScale.ErrorCode.Should().Be(PayrollMessages.GradeNotFoundCode, "a profile uses one of the lot's own grades");
        tooLowHourly.ErrorCode.Should().Be(PayrollMessages.BelowMinimumWageCode);
        hourlyOnMonthly.Status.Should().Be(HttpStatusCode.BadRequest);
        noHourly.Status.Should().Be(HttpStatusCode.BadRequest);
        before.Data!.Single(s => s.StaffUserId == staff.UserId).Profile.Should().BeNull();
        created.Status.Should().Be(HttpStatusCode.OK, created.Body);
        created.Data!.FullName.Should().Be("Trần Thị Hồ Sơ");
        updated.Data!.ContractType.Should().Be("PartTime");
        after.Data!.Single(s => s.StaffUserId == staff.UserId).Profile!.HourlyRate.Should().Be(30_000);
        grades.Data!.Should().NotContain(g => !g.IsActive);
    }

    [Fact]
    public async Task ManagerProfiles_UseTheLotsRegionForTheMinimumWage()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        await PutAsync<object>(LotPayroll(lot.Id, "settings"), new { region = 4, weeklyRestDay = "Sunday" }, manager);

        var result = await PutAsync<object>(LotPayroll(lot.Id, $"profiles/{staff.UserId}"), Profile(await LotGradeAsync(lot.Id, manager, "STAFF-1"), "PartTime", 20_000), manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body); // 20,000 is above the region IV minimum of 17,800
    }

    [Fact]
    public async Task ManagerProfiles_RejectAMonthlyGradeUnderTheLotsMinimumWage()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        // A 4,000,000 grade is lawful in region IV (3,700,000) but not after the lot moves to region I (5,310,000)
        await PutAsync<object>(LotPayroll(lot.Id, "settings"), new { region = 4, weeklyRestDay = "Sunday" }, manager);
        var low = await PostAsync<GradeView>(LotPayroll(lot.Id, "grades"),
            new { code = $"LOW-{Tag()}"[..12], title = "Lương vùng IV", category = "Staff", level = 1, monthlySalary = 4_000_000, positionAllowance = 0 }, manager);
        await PutAsync<object>(LotPayroll(lot.Id, "settings"), new { region = 1, weeklyRestDay = "Sunday" }, manager);

        var result = await PutAsync<object>(LotPayroll(lot.Id, $"profiles/{staff.UserId}"), Profile(low.Data!.Id), manager);

        low.Status.Should().Be(HttpStatusCode.Created, low.Body);
        result.ErrorCode.Should().Be(PayrollMessages.BelowMinimumWageCode);
    }

    internal sealed record RuleView(Guid Id, Domain.Entities.PayrollRuleValues Values);

    internal sealed record GradeView(Guid Id, string Code, string Title, string Category, bool IsActive);

    internal sealed record SettingView(int Region, string WeeklyRestDay, bool IsDefault, Guid? UpdatedBy, string? UpdatedByName, DateTimeOffset? UpdatedAt);

    internal sealed record ProfileView(Guid StaffUserId, string? FullName, string ContractType, decimal HourlyRate, Guid PayGradeId);

    internal sealed record StaffPayView(Guid StaffUserId, string? FullName, ProfileView? Profile);
}
