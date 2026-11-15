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
    protected Task<Guid> GradeAsync(string code) => Factory.WithDbAsync(db => db.PayGrades.Where(g => g.Code == code).Select(g => g.Id).SingleAsync());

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

            var approved = await PostAsync<SummaryView>($"{AdminBase}/periods/{period.Period.Id}/approve", null, admin);
            approved.Data!.Status.Should().Be("Approved");
            (await PutAsync<object>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/payslips/{newRowId}/adjustments"),
                new { bonus = 0, advance = 0, deduction = 0 }, manager)).ErrorCode.Should().Be(PayrollMessages.PeriodStateCode);
            (await PostAsync<object>(LotPayroll(lot.Id, $"periods/{period.Period.Id}/recalculate"), null, manager)).ErrorCode.Should().Be(PayrollMessages.PeriodStateCode);
            (await PostAsync<SummaryView>($"{AdminBase}/periods/{period.Period.Id}/finalize", null, admin)).Data!.Status.Should().Be("Finalized");

            var mine = await GetAsync<List<SlipView>>("/api/v1/staff/payslips", staff);
            mine.Data.Should().ContainSingle();
            mine.Data![0].Month.Should().Be(10);
            mine.Data[0].Lines.Should().Contain(l => l.Code == "BONUS" && l.Amount == 1_000_000);

            var paid = await PostAsync<SummaryView>($"{AdminBase}/periods/{period.Period.Id}/mark-paid", new { paidOn = "2026-11-05" }, admin);
            paid.Data!.Status.Should().Be("Paid");
            paid.Data.PaidOn.Should().Be("2026-11-05");
            (await PostAsync<object>($"{AdminBase}/periods/{period.Period.Id}/reopen", null, admin)).ErrorCode.Should().Be(PayrollMessages.PeriodStateCode);

            var csv = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, LotPayroll(lot.Id, $"periods/{period.Period.Id}/export.csv"))
            {
                Headers = { Authorization = new("Bearer", manager.Token) }
            });
            csv.StatusCode.Should().Be(HttpStatusCode.OK);
            var text = await csv.Content.ReadAsStringAsync();
            text.Should().Contain("Họ tên").And.Contain("Nguyễn Văn Lương").And.Contain("Tổng cộng");

            var list = await GetAsync<List<SummaryView>>(LotPayroll(lot.Id, "periods"), manager);
            list.Data!.Select(p => p.Id).Should().Equal(period.Period.Id);
            (await GetAsync<List<SummaryView>>($"{AdminBase}/periods?lotId={lot.Id}&status=Paid", admin)).Data.Should().ContainSingle();
        });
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
            (await PostAsync<object>($"{AdminBase}/periods/{id}/mark-paid", new { }, NewAdmin())).Status.Should().Be(HttpStatusCode.BadRequest); // needs a date
        });
    }

    [Fact]
    public async Task ManagersPayroll_ByTheAdmin_PaysTheFullMonth()
    {
        var admin = NewAdmin();
        var managerId = Guid.NewGuid();
        Factory.StaffDirectory.Add(managerId, "Quản Lý Bãi");

        await InMidNovemberAsync(async () =>
        {
            var profile = await PutAsync<ProfileView>($"{AdminBase}/profiles/{managerId}", new
            {
                contractType = "FullTime", payGradeId = await GradeAsync("MGR-2"), hourlyRate = 0, responsibilityAllowance = 0,
                mealAllowance = 0, dependents = 1, longTermContract = true, employmentStartDate = "2021-03-01"
            }, admin);
            profile.Status.Should().Be(HttpStatusCode.OK, profile.Body);
            (await GetAsync<List<ProfileView>>($"{AdminBase}/profiles/managers", admin)).Data!.Should().Contain(p => p.StaffUserId == managerId);

            var created = await PostAsync<PeriodView>($"{AdminBase}/periods/managers", new { year = 2026, month = 6 }, admin);

            created.Status.Should().Be(HttpStatusCode.Created, created.Body);
            var row = created.Data!.Payslips.Single(p => p.StaffUserId == managerId);
            row.PaidDays.Should().Be(26); // June 2026: 30 days minus 4 Sundays
            row.Gross.Should().Be(21_000_000);
            row.Net.Should().Be(18_795_000); // the payroll plan's example
            var id = created.Data.Period.Id;
            (await GetAsync<PeriodView>($"{AdminBase}/periods/{id}", admin)).Data!.Period.ParkingLotId.Should().BeNull();
            (await GetAsync<SlipView>($"{AdminBase}/periods/{id}/payslips/{row.Id}", admin)).Data!.Lines.Should().Contain(l => l.Code == "POSITION");
            (await PostAsync<PeriodView>($"{AdminBase}/periods/{id}/recalculate", null, admin)).Status.Should().Be(HttpStatusCode.OK);
            var slipId = (await GetAsync<PeriodView>($"{AdminBase}/periods/{id}", admin)).Data!.Payslips.Single(p => p.StaffUserId == managerId).Id;
            (await PutAsync<PeriodView>($"{AdminBase}/periods/{id}/payslips/{slipId}/adjustments", new { bonus = 2_000_000, advance = 0, deduction = 0 }, admin))
                .Data!.Payslips.Single(p => p.StaffUserId == managerId).Bonus.Should().Be(2_000_000);
            (await PostAsync<object>($"{AdminBase}/periods/{id}/approve", null, admin)).Status.Should().Be(HttpStatusCode.OK);
            (await PostAsync<object>($"{AdminBase}/periods/{id}/reopen", null, admin)).Status.Should().Be(HttpStatusCode.OK);
            (await GetAsync<List<SummaryView>>($"{AdminBase}/periods?managersOnly=true&status=Draft", admin)).Data!.Should().Contain(p => p.Id == id);
            var export = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"{AdminBase}/periods/{id}/export.csv")
            {
                Headers = { Authorization = new("Bearer", admin.Token) }
            });
            (await export.Content.ReadAsStringAsync()).Should().Contain("Quản Lý Bãi");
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
    public async Task Grades_CanBeCreatedUpdatedAndListed_WithUniqueCodes()
    {
        var admin = NewAdmin();
        var code = $"T-{Tag()}"[..12];

        var created = await PostAsync<GradeView>($"{AdminBase}/grades",
            new { code, title = "Bậc thử", category = "Staff", level = 4, monthlySalary = 8_000_000, positionAllowance = 0, isActive = false }, admin);
        var duplicate = await PostAsync<object>($"{AdminBase}/grades",
            new { code, title = "Trùng", category = "Staff", level = 4, monthlySalary = 8_000_000, positionAllowance = 0 }, admin);
        var updated = await PutAsync<GradeView>($"{AdminBase}/grades/{created.Data!.Id}",
            new { code, title = "Bậc thử 2", category = "ShiftLead", level = 3, monthlySalary = 9_500_000, positionAllowance = 500_000, isActive = true }, admin);
        var missing = await PutAsync<object>($"{AdminBase}/grades/{Guid.NewGuid()}",
            new { code = "NEW-X", title = "x", category = "Staff", level = 1, monthlySalary = 1, positionAllowance = 0 }, admin);
        var invalid = await PostAsync<object>($"{AdminBase}/grades", new { code = "", title = "", category = "Staff", level = 0, monthlySalary = 0, positionAllowance = -1 }, admin);
        var active = await GetAsync<List<GradeView>>($"{AdminBase}/grades", admin);
        var all = await GetAsync<List<GradeView>>($"{AdminBase}/grades?includeInactive=true", admin);

        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        created.Data.IsActive.Should().BeFalse();
        duplicate.ErrorCode.Should().Be(PayrollMessages.GradeCodeTakenCode);
        updated.Data!.Title.Should().Be("Bậc thử 2");
        updated.Data.Category.Should().Be("ShiftLead");
        missing.ErrorCode.Should().Be(PayrollMessages.GradeNotFoundCode);
        invalid.Status.Should().Be(HttpStatusCode.BadRequest);
        active.Data!.Should().Contain(g => g.Code == "STAFF-1");
        all.Data!.Count.Should().BeGreaterThanOrEqualTo(active.Data.Count);
    }

    [Fact]
    public async Task Holidays_CanBeAddedOncePerDate_AndDeleted()
    {
        var admin = NewAdmin();
        var date = new DateOnly(2035, 3, 8).AddDays(Random.Shared.Next(0, 200));

        var added = await PostAsync<HolidayDto>($"{AdminBase}/holidays", new { date = date.ToString("yyyy-MM-dd"), name = "Ngày thử" }, admin);
        var again = await PostAsync<object>($"{AdminBase}/holidays", new { date = date.ToString("yyyy-MM-dd"), name = "Trùng" }, admin);
        var year = await GetAsync<List<HolidayDto>>($"{AdminBase}/holidays?year={date.Year}", admin);
        var deleted = await DeleteAsync<object>($"{AdminBase}/holidays/{added.Data!.Id}", admin);
        var gone = await DeleteAsync<object>($"{AdminBase}/holidays/{added.Data.Id}", admin);
        var badYear = await GetAsync<object>($"{AdminBase}/holidays?year=1990", admin);
        var y2026 = await GetAsync<List<HolidayDto>>($"{AdminBase}/holidays?year=2026", admin);

        added.Status.Should().Be(HttpStatusCode.Created, added.Body);
        again.ErrorCode.Should().Be(PayrollMessages.HolidayExistsCode);
        year.Data!.Should().Contain(h => h.Id == added.Data.Id);
        deleted.Status.Should().Be(HttpStatusCode.NoContent);
        gone.ErrorCode.Should().Be(PayrollMessages.HolidayNotFoundCode);
        badYear.Status.Should().Be(HttpStatusCode.BadRequest);
        y2026.Data!.Should().HaveCount(12);
    }

    [Fact]
    public async Task LotSettings_DefaultToRegionOne_AndOnlyExistingLotsCanBeSet()
    {
        var admin = NewAdmin();
        var (manager, lot, _) = await LotWithStaffAsync();

        var before = await GetAsync<SettingView>(LotPayroll(lot.Id, "settings"), manager);
        var saved = await PutAsync<SettingView>($"{AdminBase}/lot-settings/{lot.Id}", new { region = 3, weeklyRestDay = "Monday" }, admin);
        var resaved = await PutAsync<SettingView>($"{AdminBase}/lot-settings/{lot.Id}", new { region = 2, weeklyRestDay = "Sunday" }, admin);
        var after = await GetAsync<SettingView>($"{AdminBase}/lot-settings/{lot.Id}", admin);
        var unknown = await PutAsync<object>($"{AdminBase}/lot-settings/{Guid.NewGuid()}", new { region = 1, weeklyRestDay = "Sunday" }, admin);
        var invalid = await PutAsync<object>($"{AdminBase}/lot-settings/{lot.Id}", new { region = 5, weeklyRestDay = "Sunday" }, admin);

        (before.Data!.Region, before.Data.WeeklyRestDay, before.Data.IsDefault).Should().Be((1, "Sunday", true));
        saved.Data!.Region.Should().Be(3);
        resaved.Data!.Region.Should().Be(2);
        (after.Data!.Region, after.Data.IsDefault).Should().Be((2, false));
        unknown.Status.Should().Be(HttpStatusCode.NotFound);
        invalid.Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ManagerProfiles_OnlyForTheLotsStaff_NotOnManagerGrades_AndNotUnderTheMinimumWage()
    {
        var (manager, lot, staff) = await LotWithStaffAsync("Trần Thị Hồ Sơ");
        var staff1 = await GradeAsync("STAFF-1");
        var url = LotPayroll(lot.Id, $"profiles/{staff.UserId}");

        var notOnLot = await PutAsync<object>(LotPayroll(lot.Id, $"profiles/{Guid.NewGuid()}"), Profile(staff1), manager);
        var managerGrade = await PutAsync<object>(url, Profile(await GradeAsync("MGR-1")), manager);
        var unknownGrade = await PutAsync<object>(url, Profile(Guid.NewGuid()), manager);
        var tooLowHourly = await PutAsync<object>(url, Profile(staff1, "PartTime", 20_000), manager); // region I minimum is 25,500
        var hourlyOnMonthly = await PutAsync<object>(url, Profile(staff1, "FullTime", 30_000), manager);
        var noHourly = await PutAsync<object>(url, Profile(staff1, "Seasonal"), manager);
        var before = await GetAsync<List<StaffPayView>>(LotPayroll(lot.Id, "profiles"), manager);
        var created = await PutAsync<ProfileView>(url, Profile(staff1), manager);
        var updated = await PutAsync<ProfileView>(url, Profile(staff1, "PartTime", 30_000), manager);
        var after = await GetAsync<List<StaffPayView>>(LotPayroll(lot.Id, "profiles"), manager);
        var grades = await GetAsync<List<GradeView>>(LotPayroll(lot.Id, "grades"), manager);

        notOnLot.ErrorCode.Should().Be(PayrollMessages.StaffNotOnLotCode);
        managerGrade.ErrorCode.Should().Be(PayrollMessages.GradeNotAllowedCode);
        unknownGrade.ErrorCode.Should().Be(PayrollMessages.GradeNotFoundCode);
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
        var admin = NewAdmin();
        var (manager, lot, staff) = await LotWithStaffAsync();
        await PutAsync<object>($"{AdminBase}/lot-settings/{lot.Id}", new { region = 4, weeklyRestDay = "Sunday" }, admin);

        var result = await PutAsync<object>(LotPayroll(lot.Id, $"profiles/{staff.UserId}"), Profile(await GradeAsync("STAFF-1"), "PartTime", 20_000), manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body); // 20,000 is above the region IV minimum of 17,800
    }

    [Fact]
    public async Task AdminProfiles_UseRegionOne_AndRejectAGradeUnderIt()
    {
        var admin = NewAdmin();
        var low = await PostAsync<GradeView>($"{AdminBase}/grades",
            new { code = $"LOW-{Tag()}"[..12], title = "Dưới lương tối thiểu", category = "Staff", level = 1, monthlySalary = 4_000_000, positionAllowance = 0 }, admin);

        var result = await PutAsync<object>($"{AdminBase}/profiles/{Guid.NewGuid()}", Profile(low.Data!.Id), admin);

        result.ErrorCode.Should().Be(PayrollMessages.BelowMinimumWageCode);
    }

    internal sealed record RuleView(Guid Id, Domain.Entities.PayrollRuleValues Values);

    internal sealed record GradeView(Guid Id, string Code, string Title, string Category, bool IsActive);

    internal sealed record SettingView(int Region, string WeeklyRestDay, bool IsDefault);

    internal sealed record ProfileView(Guid StaffUserId, string? FullName, string ContractType, decimal HourlyRate);

    internal sealed record StaffPayView(Guid StaffUserId, string? FullName, ProfileView? Profile);
}
