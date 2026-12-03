using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Services;
using SmartParking.Workforce.Tests.Shifts;

namespace SmartParking.Workforce.Tests.Payroll;

/// <summary>Rules of the payroll, overtime, leave and swap entities.</summary>
public class PayrollEntityTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

    private static ShiftAssignment Assignment(Guid? staff = null, Guid? lot = null, DateOnly? date = null)
    {
        var shift = Shift.Create(lot ?? Guid.NewGuid(), "Ca", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, Now);
        return ShiftAssignment.Create(shift, staff ?? Guid.NewGuid(), date ?? new DateOnly(2026, 11, 20), ShiftTestData.Position(shift), null, Guid.NewGuid(), Now);
    }

    // ---- Rule set ----

    [Fact]
    public void RuleSet_RejectsFiguresUnderTheLegalMinimums()
    {
        var ok = PayrollDefaults.Values(new DateOnly(2027, 1, 1), 2_530_000, "x");

        foreach (var bad in new[]
                 {
                     ok with { ProbationRate = 0.8m },
                     ok with { OvertimeNormalRate = 1.4m },
                     ok with { OvertimeHolidayRate = 2.5m },
                     ok with { TaxBracketLimit2 = 5_000_000 },
                     ok with { EmployeeSocialRate = 1.2m },
                     ok with { ReferenceWage = 0 },
                     ok with { MealTaxExemptCap = -1 }
                 })
        {
            var act = () => PayrollRuleSet.Create(bad, Now);
            act.Should().Throw<ArgumentException>();
        }

        PayrollRuleSet.Create(ok, Now).Note.Should().Be("x");
    }

    [Theory]
    [InlineData(1, 5_310_000, 25_500)]
    [InlineData(2, 4_730_000, 22_700)]
    [InlineData(3, 4_140_000, 20_000)]
    [InlineData(4, 3_700_000, 17_800)]
    public void RuleSet_GivesTheMinimumWageOfEachRegion(int region, decimal monthly, decimal hourly)
    {
        var rules = PayrollDefaults.RuleSets(Now)[0];

        rules.MinimumWage(region).Should().Be(monthly);
        rules.MinimumHourly(region).Should().Be(hourly);
    }

    [Fact]
    public void RuleSet_UnknownRegion_Throws()
    {
        var rules = PayrollDefaults.RuleSets(Now)[0];

        ((Action)(() => rules.MinimumWage(5))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => rules.MinimumHourly(0))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Defaults_HaveTwoRuleSets_FiveStaffGrades_AndBothYearsOfHolidays()
    {
        PayrollDefaults.RuleSets(Now).Select(r => r.EffectiveFrom).Should().Equal(new DateOnly(2026, 1, 1), new DateOnly(2026, 7, 1));
        PayrollDefaults.Grades().Select(g => g.Code).Should().OnlyHaveUniqueItems().And.Equal("STAFF-1", "STAFF-2", "STAFF-3", "LEAD-1", "LEAD-2");
        var holidays = PayrollDefaults.Holidays();
        holidays.Select(h => h.Date).Should().OnlyHaveUniqueItems();
        int CountIn(int year) => holidays.Sum(h => h.DatesIn(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31)).Count());
        CountIn(2026).Should().Be(12); // 11 days + the Giỗ Tổ make-up day
        CountIn(2027).Should().Be(11);
        holidays.Where(h => h.RepeatsYearly).Select(h => (h.Date.Month, h.Date.Day))
            .Should().BeEquivalentTo(new[] { (1, 1), (4, 30), (5, 1), (9, 2) }, "only the fixed solar dates repeat");
        holidays.Where(h => h.RepeatsYearly).Should().OnlyContain(h => h.Date.Year == 2026);
    }

    // ---- Grade, profile, lot settings, holiday ----

    [Fact]
    public void PayGrade_ValidatesAndNormalisesTheCode()
    {
        var grade = PayGrade.Create(" staff-9 ", "Nhân viên", PayGradeCategory.Staff, 1, 6_000_000, 0);

        grade.Code.Should().Be("STAFF-9");
        grade.IsActive.Should().BeTrue();
        foreach (var act in new Action[]
                 {
                     () => PayGrade.Create("", "x", PayGradeCategory.Staff, 1, 1, 0),
                     () => PayGrade.Create("A", "", PayGradeCategory.Staff, 1, 1, 0),
                     () => PayGrade.Create("A", "x", PayGradeCategory.Staff, 0, 1, 0),
                     () => PayGrade.Create("A", "x", PayGradeCategory.Staff, 1, 0, 0),
                     () => PayGrade.Create("A", "x", PayGradeCategory.Staff, 1, 1, -1),
                     () => PayGrade.Create(new string('A', 31), "x", PayGradeCategory.Staff, 1, 1, 0)
                 })
        {
            act.Should().Throw<ArgumentException>();
        }
    }

    [Fact]
    public void SalaryProfile_OnlyHourlyContractsHaveAnHourlyRate_AndSeasonalIsNeverLongTerm()
    {
        var grade = Guid.NewGuid();
        var start = new DateOnly(2026, 1, 1);
        var seasonal = SalaryProfile.Create(Guid.NewGuid(), new SalaryTerms(ContractType.Seasonal, grade, 30_000, 0, 0, 0, true, start), Guid.NewGuid(), Now);

        seasonal.LongTermContract.Should().BeFalse();
        foreach (var bad in new[]
                 {
                     new SalaryTerms(ContractType.FullTime, grade, 30_000, 0, 0, 0, true, start),
                     new SalaryTerms(ContractType.PartTime, grade, 0, 0, 0, 0, true, start),
                     new SalaryTerms(ContractType.FullTime, Guid.Empty, 0, 0, 0, 0, true, start),
                     new SalaryTerms(ContractType.FullTime, grade, 0, -1, 0, 0, true, start),
                     new SalaryTerms(ContractType.FullTime, grade, 0, 0, 0, 21, true, start)
                 })
        {
            var act = () => SalaryProfile.Create(Guid.NewGuid(), bad, Guid.NewGuid(), Now);
            act.Should().Throw<ArgumentException>();
        }

        ((Action)(() => SalaryProfile.Create(Guid.Empty, new SalaryTerms(ContractType.FullTime, grade, 0, 0, 0, 0, true, start), Guid.NewGuid(), Now)))
            .Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("2020-03-01", 2026, 13)] // 5 full years: one extra day
    [InlineData("2025-01-01", 2026, 12)]
    [InlineData("2026-04-10", 2026, 9)] // first year: 9 of 12 months
    [InlineData("2026-12-01", 2026, 1)]
    [InlineData("2027-01-05", 2026, 0)]
    public void SalaryProfile_AnnualLeave_GrowsWithSeniority_AndIsProportionalInTheFirstYear(string start, int year, double days)
    {
        var profile = SalaryProfile.Create(Guid.NewGuid(),
            new SalaryTerms(ContractType.FullTime, Guid.NewGuid(), 0, 0, 0, 0, true, DateOnly.Parse(start)), Guid.NewGuid(), Now);

        profile.AnnualLeaveDays(year).Should().Be((decimal)days);
    }

    [Fact]
    public void LotSettings_DefaultToRegionOneAndSunday_AndRejectAnUnknownRegion()
    {
        var setting = LotPayrollSetting.Default(Guid.NewGuid());

        (setting.Region, setting.WeeklyRestDay).Should().Be((1, DayOfWeek.Sunday));
        ((Action)(() => setting.Update(5, DayOfWeek.Monday))).Should().Throw<ArgumentException>();
        ((Action)(() => LotPayrollSetting.Create(Guid.Empty, 1, DayOfWeek.Sunday))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Holiday_NeedsAName()
    {
        PublicHoliday.Create(new DateOnly(2026, 1, 1), "  Tết  ").Name.Should().Be("Tết");
        ((Action)(() => PublicHoliday.Create(new DateOnly(2026, 1, 1), " "))).Should().Throw<ArgumentException>();
    }

    // ---- Overtime ----

    [Fact]
    public void Overtime_MustBeRightBeforeOrAfterTheShift_AndAtMostFourHours()
    {
        var a = Assignment();

        OvertimeRequest.Create(a, a.EndsAt, a.EndsAt.AddHours(2), "Bàn giao muộn", Now).Minutes.Should().Be(120);
        OvertimeRequest.Create(a, a.StartsAt.AddHours(-1), a.StartsAt, "Mở cổng sớm", Now).Minutes.Should().Be(60);
        foreach (var (from, to, reason) in new[]
                 {
                     (a.StartsAt, a.StartsAt.AddHours(1), "Trùng giờ ca"),
                     (a.EndsAt, a.EndsAt.AddHours(5), "Quá bốn giờ"),
                     (a.EndsAt.AddHours(3), a.EndsAt.AddHours(5), "Quá xa ca"),
                     (a.EndsAt, a.EndsAt, "Không có phút"),
                     (a.EndsAt, a.EndsAt.AddHours(1), "Ngắn")
                 })
        {
            var act = () => OvertimeRequest.Create(a, from, to, reason, Now);
            act.Should().Throw<ArgumentException>();
        }
    }

    [Fact]
    public void Overtime_IsReviewedOnce_AndPaysOnlyTheClockedPart()
    {
        var a = Assignment();
        var request = OvertimeRequest.Create(a, a.EndsAt, a.EndsAt.AddHours(2), "Bàn giao muộn", Now);

        request.Approve(Guid.NewGuid(), Now, "  ok ");

        request.Status.Should().Be(OvertimeStatus.Approved);
        request.ReviewNote.Should().Be("ok");
        ((Action)(() => request.Reject(Guid.NewGuid(), Now, "no"))).Should().Throw<InvalidOperationException>();
        request.WorkedWindow(a.StartsAt, a.EndsAt.AddMinutes(45)).Should().Be((a.EndsAt, a.EndsAt.AddMinutes(45)));
        var (from, to) = request.WorkedWindow(a.StartsAt, a.EndsAt.AddMinutes(-10)); // left before the overtime
        (to - from).Should().Be(TimeSpan.Zero);
    }

    // ---- Leave ----

    [Fact]
    public void Leave_PersonalLeaveHasItsLegalLimit_AndOnlyPaidKindsArePaid()
    {
        var staff = Guid.NewGuid();
        var lot = Guid.NewGuid();
        var day = new DateOnly(2026, 11, 20);

        LeaveRequest.Create(staff, lot, LeaveType.Marriage, day, day.AddDays(2), 3, "Đám cưới", Now).IsPaid.Should().BeTrue();
        LeaveRequest.Create(staff, lot, LeaveType.Sick, day, day, 1, "Bị sốt cao", Now).IsPaid.Should().BeFalse();
        LeaveRequest.Create(staff, lot, LeaveType.Unpaid, day, day, 1, "Việc gia đình", Now).IsPaid.Should().BeFalse();
        foreach (var act in new Action[]
                 {
                     () => LeaveRequest.Create(staff, lot, LeaveType.ChildMarriage, day, day.AddDays(1), 2, "Con cưới vợ", Now),
                     () => LeaveRequest.Create(staff, lot, LeaveType.Annual, day, day.AddDays(-1), 1, "Ngược ngày", Now),
                     () => LeaveRequest.Create(staff, lot, LeaveType.Annual, day, day.AddDays(31), 20, "Quá dài", Now),
                     () => LeaveRequest.Create(staff, lot, LeaveType.Annual, day, day, 0, "Không ngày", Now),
                     () => LeaveRequest.Create(staff, lot, LeaveType.Annual, day, day, 1, "Ngắn", Now),
                     () => LeaveRequest.Create(Guid.Empty, lot, LeaveType.Annual, day, day, 1, "Thiếu người", Now)
                 })
        {
            act.Should().Throw<ArgumentException>();
        }
    }

    [Fact]
    public void Leave_CanBeCancelledOrReviewedOnlyWhilePending()
    {
        var day = new DateOnly(2026, 11, 20);
        var cancelled = LeaveRequest.Create(Guid.NewGuid(), Guid.NewGuid(), LeaveType.Annual, day, day, 1, "Nghỉ phép năm", Now);
        var rejected = LeaveRequest.Create(Guid.NewGuid(), Guid.NewGuid(), LeaveType.Annual, day, day, 1, "Nghỉ phép năm", Now);

        cancelled.Cancel(Now);
        rejected.Reject(Guid.NewGuid(), Now, "Thiếu người trực");

        cancelled.Status.Should().Be(RequestStatus.Cancelled);
        rejected.Status.Should().Be(RequestStatus.Rejected);
        ((Action)(() => cancelled.Approve(Guid.NewGuid(), Now, null))).Should().Throw<InvalidOperationException>();
        ((Action)(() => rejected.Cancel(Now))).Should().Throw<InvalidOperationException>();
    }

    // ---- Shift swap ----

    [Fact]
    public void Swap_GoesColleagueThenManager_AndMovesOnlyUnstartedShifts()
    {
        var lot = Guid.NewGuid();
        var mine = Assignment(lot: lot);
        var colleague = Guid.NewGuid();
        var theirs = Assignment(colleague, lot, new DateOnly(2026, 11, 21));
        var swap = ShiftSwapRequest.Create(mine, colleague, theirs, " Đổi giúp mình ", Now);

        ((Action)(() => swap.Approve(Guid.NewGuid(), Now, null))).Should().Throw<InvalidOperationException>();
        swap.Answer(true, Now);
        swap.Approve(Guid.NewGuid(), Now, null);
        mine.Reassign(colleague, Guid.NewGuid(), Now);
        theirs.Reassign(swap.RequesterId, Guid.NewGuid(), Now);

        swap.Status.Should().Be(RequestStatus.Approved);
        swap.Message.Should().Be("Đổi giúp mình");
        mine.StaffUserId.Should().Be(colleague);
        ((Action)(() => mine.Reassign(Guid.NewGuid(), Guid.NewGuid(), mine.StartsAt))).Should().Throw<InvalidOperationException>();
        ((Action)(() => mine.Reassign(Guid.Empty, Guid.NewGuid(), Now))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Swap_RejectsSelfOtherLotsAndStartedShifts_AndCanBeWithdrawnUntilDecided()
    {
        var mine = Assignment();
        var colleague = Guid.NewGuid();

        foreach (var act in new Action[]
                 {
                     () => ShiftSwapRequest.Create(mine, mine.StaffUserId, null, null, Now),
                     () => ShiftSwapRequest.Create(mine, colleague, Assignment(colleague), null, Now), // another lot
                     () => ShiftSwapRequest.Create(mine, colleague, Assignment(Guid.NewGuid(), mine.ParkingLotId), null, Now), // not theirs
                     () => ShiftSwapRequest.Create(mine, colleague, null, null, mine.StartsAt),
                     () => ShiftSwapRequest.Create(mine, colleague, null, new string('x', 501), Now)
                 })
        {
            act.Should().Throw<ArgumentException>();
        }

        var declined = ShiftSwapRequest.Create(mine, colleague, null, null, Now);
        declined.Answer(false, Now);
        declined.Status.Should().Be(RequestStatus.Declined);
        ((Action)(() => declined.Cancel(Now))).Should().Throw<InvalidOperationException>();

        var withdrawn = ShiftSwapRequest.Create(mine, colleague, null, null, Now);
        withdrawn.Answer(true, Now);
        withdrawn.Cancel(Now);
        withdrawn.Status.Should().Be(RequestStatus.Cancelled);

        var rejected = ShiftSwapRequest.Create(mine, colleague, null, null, Now);
        rejected.Answer(true, Now);
        rejected.Reject(Guid.NewGuid(), Now, "Không đủ người");
        rejected.ReviewNote.Should().Be("Không đủ người");
    }

    // ---- Payroll period ----

    [Fact]
    public void Period_MovesDraftApprovedFinalizedPaid_AndOnlyTheDraftCanChange()
    {
        var period = PayrollPeriod.Create(Guid.NewGuid(), 2026, 12, Guid.NewGuid(), Now);
        var staff = Guid.NewGuid();
        var missing = Guid.NewGuid();
        var calc = PayrollCalculator.Calculate(PayrollDefaults.RuleSets(Now)[1], 1,
            new PayrollEmployee(ContractType.FullTime, 7_600_000, 0, 0, 0, 0, 0, true),
            new PayrollWork(27, 27, 0, 0, 0, 0, []), PayrollAdjustment.None);

        period.SetCalculation(Guid.NewGuid(), 27, [Payslip.Create(period.Id, staff, "A", "Nhân viên", ContractType.FullTime,
            new PayrollAdjustment(0, 0, 0, "  "), calc)], [missing], Now);
        period.Approve(Guid.NewGuid(), Now);
        ((Action)(() => period.EnsureDraft())).Should().Throw<InvalidOperationException>();
        period.Reopen();
        period.ApprovedBy.Should().BeNull();
        period.Approve(Guid.NewGuid(), Now);
        period.Finalize(Guid.NewGuid(), Now);
        ((Action)(() => period.Approve(Guid.NewGuid(), Now))).Should().Throw<InvalidOperationException>();
        period.MarkPaid(new DateOnly(2027, 1, 5));

        period.Status.Should().Be(PayrollPeriodStatus.Paid);
        period.PaidOn.Should().Be(new DateOnly(2027, 1, 5));
        period.MissingProfileIds().Should().Equal(missing);
        (period.FirstDay, period.LastDay).Should().Be((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));
        var slip = period.Payslips.Single();
        slip.AdjustmentNote.Should().BeNull();
        slip.Lines.Select(l => l.SortOrder).Should().BeInAscendingOrder();
        slip.Adjustments.Should().Be(new PayrollAdjustment(0, 0, 0, null));
        ((Action)(() => PayrollPeriod.Create(Guid.NewGuid(), 2026, 13, Guid.NewGuid(), Now))).Should().Throw<ArgumentException>().WithParameterName("month");
        ((Action)(() => PayrollPeriod.Create(Guid.NewGuid(), 2026, 0, Guid.NewGuid(), Now))).Should().Throw<ArgumentException>().WithParameterName("month");
        ((Action)(() => PayrollPeriod.Create(Guid.NewGuid(), 1999, 1, Guid.NewGuid(), Now))).Should().Throw<ArgumentException>().WithParameterName("month");
        ((Action)(() => PayrollPeriod.Create(Guid.NewGuid(), 2101, 1, Guid.NewGuid(), Now))).Should().Throw<ArgumentException>().WithParameterName("month");
        ((Action)(() => PayrollPeriod.Create(Guid.Empty, 2026, 12, Guid.NewGuid(), Now))).Should().Throw<ArgumentException>().WithParameterName("parkingLotId");
    }

    // ---- Lot-owned setup ----

    [Fact]
    public void Grade_BelongsToALotOrTheStartingScale_AndCopiesKeepTheValues()
    {
        var lot = Guid.NewGuid();
        var starting = PayGrade.Create("STAFF-9", "Nhân viên", PayGradeCategory.Staff, 2, 6_500_000, 200_000);
        starting.Update("STAFF-9", "Nhân viên", PayGradeCategory.Staff, 2, 6_500_000, 200_000, false);

        var copy = starting.CopyFor(lot);

        starting.ParkingLotId.Should().BeNull();
        copy.ParkingLotId.Should().Be(lot);
        copy.Id.Should().NotBe(starting.Id);
        (copy.Code, copy.Title, copy.Category, copy.Level, copy.MonthlySalary, copy.PositionAllowance, copy.IsActive)
            .Should().Be(("STAFF-9", "Nhân viên", PayGradeCategory.Staff, 2, 6_500_000m, 200_000m, false));
        ((Action)(() => PayGrade.Create("A", "x", PayGradeCategory.Staff, 1, 1, 0, Guid.Empty))).Should().Throw<ArgumentException>().WithParameterName("parkingLotId");
        ((Action)(() => starting.CopyFor(Guid.Empty))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Profile_MovesToTheLotsGrade_WithoutChangingWhoLastEditedIt()
    {
        var editor = Guid.NewGuid();
        var profile = SalaryProfile.Create(Guid.NewGuid(), new SalaryTerms(ContractType.FullTime, Guid.NewGuid(), 0, 0, 0, 0, true, new DateOnly(2025, 1, 1)), editor, Now);
        var lotGrade = Guid.NewGuid();

        profile.MoveToGrade(lotGrade);

        (profile.PayGradeId, profile.UpdatedBy, profile.UpdatedAt).Should().Be((lotGrade, editor, Now));
        ((Action)(() => profile.MoveToGrade(Guid.Empty))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void LotSetting_RecordsWhoChangedIt_AndNeedsATimeWithAPerson()
    {
        var manager = Guid.NewGuid();
        var system = LotPayrollSetting.Create(Guid.NewGuid(), 1, DayOfWeek.Sunday);
        var set = LotPayrollSetting.Create(Guid.NewGuid(), 2, DayOfWeek.Monday, manager, Now.ToOffset(TimeSpan.FromHours(7)));

        (system.UpdatedBy, system.UpdatedAt).Should().Be(((Guid?)null, (DateTimeOffset?)null));
        (set.UpdatedBy, set.UpdatedAt!.Value.Offset).Should().Be((manager, TimeSpan.Zero));
        set.Update(3, DayOfWeek.Sunday);
        set.UpdatedBy.Should().Be(manager, "a change by the system keeps the last person");
        ((Action)(() => set.Update(1, DayOfWeek.Sunday, manager))).Should().Throw<ArgumentException>().WithParameterName("at");
    }

    [Fact]
    public void Holiday_IsNationalOrALotsOwnDayOff()
    {
        var lot = Guid.NewGuid();

        PublicHoliday.Create(new DateOnly(2026, 6, 1), "Ngày bãi").ParkingLotId.Should().BeNull();
        PublicHoliday.Create(new DateOnly(2026, 6, 1), "Ngày bãi", lot).ParkingLotId.Should().Be(lot);
        ((Action)(() => PublicHoliday.Create(new DateOnly(2026, 6, 1), "x", Guid.Empty))).Should().Throw<ArgumentException>().WithParameterName("parkingLotId");
    }

    [Fact]
    public void YearlyDay_FallsOnTheSameDayEveryYear_FromItsFirstYear()
    {
        var yearly = PublicHoliday.Create(new DateOnly(2026, 6, 1), "Thành lập bãi", Guid.NewGuid(), repeatsYearly: true);
        var once = PublicHoliday.Create(new DateOnly(2026, 6, 1), "Một lần");

        yearly.RepeatsYearly.Should().BeTrue();
        once.RepeatsYearly.Should().BeFalse();
        yearly.DatesIn(new DateOnly(2024, 1, 1), new DateOnly(2028, 12, 31))
            .Should().Equal(new DateOnly(2026, 6, 1), new DateOnly(2027, 6, 1), new DateOnly(2028, 6, 1));
        yearly.DatesIn(new DateOnly(2030, 6, 2), new DateOnly(2031, 5, 31)).Should().BeEmpty();
        yearly.DatesIn(new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31)).Should().BeEmpty();
        once.DatesIn(new DateOnly(2026, 1, 1), new DateOnly(2027, 12, 31)).Should().Equal(new DateOnly(2026, 6, 1));
        once.DatesIn(new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31)).Should().BeEmpty();
    }

    [Fact]
    public void YearlyDay_OverlapsTheSameDayInItsYears_AndIsNeverOn29February()
    {
        var yearly = PublicHoliday.Create(new DateOnly(2026, 6, 1), "Thành lập bãi", repeatsYearly: true);
        var once = PublicHoliday.Create(new DateOnly(2028, 6, 1), "Một lần");

        yearly.Overlaps(new DateOnly(2030, 6, 1), false).Should().BeTrue();
        yearly.Overlaps(new DateOnly(2025, 6, 1), false).Should().BeFalse("the yearly day starts in 2026");
        yearly.Overlaps(new DateOnly(2020, 6, 1), true).Should().BeTrue("both repeat, they meet from 2026 on");
        yearly.Overlaps(new DateOnly(2030, 6, 2), true).Should().BeFalse();
        once.Overlaps(new DateOnly(2027, 6, 1), true).Should().BeTrue("a day repeating from 2027 meets it in 2028");
        once.Overlaps(new DateOnly(2029, 6, 1), true).Should().BeFalse();
        once.Overlaps(new DateOnly(2028, 6, 1), false).Should().BeTrue();
        PublicHoliday.Create(new DateOnly(2028, 2, 29), "Nhuận").RepeatsYearly.Should().BeFalse();
        ((Action)(() => PublicHoliday.Create(new DateOnly(2028, 2, 29), "Nhuận", repeatsYearly: true)))
            .Should().Throw<ArgumentException>().WithParameterName("repeatsYearly");
    }
}
