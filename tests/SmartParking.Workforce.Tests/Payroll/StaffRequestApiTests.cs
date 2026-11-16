using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Application.Features.Payroll;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Services;
using SmartParking.Workforce.Tests.Infrastructure;
using SmartParking.Workforce.Tests.Shifts;

namespace SmartParking.Workforce.Tests.Payroll;

/// <summary>Overtime, leave and shift swap requests between staff and their lot manager.</summary>
[Collection(WorkforceApiCollection.Name)]
public class StaffRequestApiTests : PayrollApiTestBase
{
    private const string Staff = "/api/v1/staff";

    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public StaffRequestApiTests(WorkforceApiFactory factory) : base(factory) { }

    /// <summary>
    /// Saves a shift of a person at a lot.
    /// </summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="staffId">The person.</param>
    /// <param name="date">The work date.</param>
    /// <param name="start">Start time.</param>
    /// <param name="end">End time.</param>
    /// <returns>The shift.</returns>
    private async Task<ShiftAssignment> ShiftAsync(Guid lotId, Guid staffId, DateOnly date, int start = 8, int end = 16)
    {
        var shift = Shift.Create(lotId, $"Ca {Tag()}", new TimeOnly(start, 0), new TimeOnly(end, 0), 0, null, DateTimeOffset.UtcNow);
        var a = ShiftAssignment.Create(shift, staffId, date, ShiftTestData.Position(shift), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
        await Factory.WithDbAsync(async db =>
        {
            db.Shifts.Add(shift);
            db.ShiftAssignments.Add(a);
            return await db.SaveChangesAsync();
        });
        return a;
    }

    private static string Review(Guid lotId, string kind, Guid id) => LotPayroll(lotId, $"{kind}/{id}/review");

    // ---- Overtime ----

    [Fact]
    public async Task Overtime_IsAskedAroundAShift_AndApprovedWithinTheLegalCaps()
    {
        var (manager, lot, staff) = await LotWithStaffAsync("Lê Văn Tăng Ca");
        var shift = await ShiftAsync(lot.Id, staff.UserId, new DateOnly(2026, 12, 7));
        var body = new { assignmentId = shift.Id, startsAt = shift.EndsAt, endsAt = shift.EndsAt.AddHours(2), reason = "Bàn giao ca muộn" };

        var sent = await PostAsync<OvertimeView>($"{Staff}/overtime-requests", body, staff);
        var overlapping = await PostAsync<object>($"{Staff}/overtime-requests", body with { startsAt = shift.EndsAt.AddHours(1), endsAt = shift.EndsAt.AddHours(3) }, staff);
        var inside = await PostAsync<object>($"{Staff}/overtime-requests", body with { startsAt = shift.StartsAt, endsAt = shift.StartsAt.AddHours(1) }, staff);
        var notMine = await PostAsync<object>($"{Staff}/overtime-requests", body, NewUser("Staff"));
        var shortReason = await PostAsync<object>($"{Staff}/overtime-requests", body with { reason = "x" }, staff);
        var list = await GetAsync<List<OvertimeView>>(LotPayroll(lot.Id, "overtime?status=Pending"), manager);
        var noNote = await PostAsync<object>(Review(lot.Id, "overtime", sent.Data!.Id), new { approve = false }, manager);
        var approved = await PostAsync<OvertimeView>(Review(lot.Id, "overtime", sent.Data.Id), new { approve = true }, manager);
        var twice = await PostAsync<object>(Review(lot.Id, "overtime", sent.Data.Id), new { approve = false, note = "Không cần" }, manager);
        var otherLot = await PostAsync<object>(Review(Guid.NewGuid(), "overtime", sent.Data.Id), new { approve = true }, manager);
        var mine = await GetAsync<List<OvertimeView>>($"{Staff}/overtime-requests", staff);

        sent.Status.Should().Be(HttpStatusCode.Created, sent.Body);
        sent.Data.Minutes.Should().Be(120);
        overlapping.ErrorCode.Should().Be(PayrollMessages.OvertimeOverlapCode);
        inside.ErrorCode.Should().Be(PayrollMessages.OvertimeWindowCode);
        notMine.Status.Should().Be(HttpStatusCode.NotFound);
        shortReason.Status.Should().Be(HttpStatusCode.BadRequest);
        list.Data!.Single().StaffName.Should().Be("Lê Văn Tăng Ca");
        noNote.Status.Should().Be(HttpStatusCode.BadRequest);
        approved.Data!.Status.Should().Be("Approved");
        twice.ErrorCode.Should().Be(PayrollMessages.RequestReviewedCode);
        otherLot.Status.Should().Be(HttpStatusCode.NotFound); // the filter: not this manager's lot
        mine.Data!.Single().Status.Should().Be("Approved");
    }

    [Fact]
    public async Task Overtime_OverFortyHoursAMonth_CannotBeApproved_ButCanBeRejected()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        var shift = await ShiftAsync(lot.Id, staff.UserId, new DateOnly(2026, 12, 8));
        await Factory.WithDbAsync(async db =>
        {
            // 39 h of overtime already approved this month (on other days of the same person)
            var template = Shift.Create(lot.Id, "x", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, DateTimeOffset.UtcNow);
            for (var day = 1; day <= 13; day++)
            {
                var other = ShiftAssignment.Create(template, staff.UserId, new DateOnly(2026, 12, day + 10), ShiftTestData.Position(template), null,
                    manager.UserId, DateTimeOffset.UtcNow);
                var ot = OvertimeRequest.Create(other, other.EndsAt, other.EndsAt.AddHours(3), "Làm thêm định kỳ", DateTimeOffset.UtcNow);
                ot.Approve(manager.UserId, DateTimeOffset.UtcNow, null);
                db.OvertimeRequests.Add(ot);
            }

            return await db.SaveChangesAsync();
        });
        var sent = await PostAsync<OvertimeView>($"{Staff}/overtime-requests",
            new { assignmentId = shift.Id, startsAt = shift.EndsAt, endsAt = shift.EndsAt.AddHours(2), reason = "Sự kiện đông xe" }, staff);

        var over = await PostAsync<object>(Review(lot.Id, "overtime", sent.Data!.Id), new { approve = true }, manager);
        var rejected = await PostAsync<OvertimeView>(Review(lot.Id, "overtime", sent.Data.Id), new { approve = false, note = "Vượt 40 giờ" }, manager);

        over.ErrorCode.Should().Be(PayrollMessages.OvertimeCapCode);
        rejected.Data!.Status.Should().Be("Rejected");
        rejected.Data.ReviewNote.Should().Be("Vượt 40 giờ");
    }

    [Fact]
    public async Task Overtime_OnALockedDay_CannotBeAskedOrReviewed()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        var shift = await ShiftAsync(lot.Id, staff.UserId, new DateOnly(2026, 12, 9));
        var sent = await PostAsync<OvertimeView>($"{Staff}/overtime-requests",
            new { assignmentId = shift.Id, startsAt = shift.EndsAt, endsAt = shift.EndsAt.AddHours(1), reason = "Bàn giao ca muộn" }, staff);
        await Factory.WithDbAsync(async db =>
        {
            db.AttendancePeriodLocks.Add(AttendancePeriodLock.Create(lot.Id, shift.WorkDate, shift.WorkDate, manager.UserId, DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });

        var ask = await PostAsync<object>($"{Staff}/overtime-requests",
            new { assignmentId = shift.Id, startsAt = shift.StartsAt.AddHours(-1), endsAt = shift.StartsAt, reason = "Mở cổng sớm" }, staff);
        var review = await PostAsync<object>(Review(lot.Id, "overtime", sent.Data!.Id), new { approve = true }, manager);

        ask.ErrorCode.Should().Be("ATTENDANCE_PERIOD_LOCKED");
        review.ErrorCode.Should().Be("ATTENDANCE_PERIOD_LOCKED");
    }

    // ---- Leave ----

    [Fact]
    public async Task Leave_CountsWorkingDays_ChecksLimitsAndBalance_AndApprovalFreesTheShifts()
    {
        var (manager, lot, staff) = await LotWithStaffAsync("Phạm Thị Nghỉ");
        await AddProfileAsync(staff.UserId, new SalaryTerms(ContractType.FullTime, await GradeAsync("STAFF-1"), 0, 0, 0, 0, true, new DateOnly(2020, 1, 1)));
        var upcoming = await ShiftAsync(lot.Id, staff.UserId, new DateOnly(2027, 3, 2));
        var url = $"{Staff}/leave-requests";

        var annual = await PostAsync<LeaveView>(url, new { type = "Annual", fromDate = "2027-03-01", toDate = "2027-03-07", reason = "Về quê thăm nhà" }, staff);
        var overlapping = await PostAsync<object>(url, new { type = "Unpaid", fromDate = "2027-03-05", toDate = "2027-03-05", reason = "Việc riêng" }, staff);
        var sundayOnly = await PostAsync<object>(url, new { type = "Unpaid", fromDate = "2027-03-14", toDate = "2027-03-14", reason = "Việc riêng" }, staff);
        var tooLongWedding = await PostAsync<object>(url, new { type = "Marriage", fromDate = "2027-04-05", toDate = "2027-04-08", reason = "Đám cưới" }, staff);
        var overBalance = await PostAsync<object>(url, new { type = "Annual", fromDate = "2027-05-03", toDate = "2027-05-31", reason = "Du lịch dài ngày" }, staff);
        var acrossYears = await PostAsync<object>(url, new { type = "Unpaid", fromDate = "2027-12-30", toDate = "2028-01-02", reason = "Nghỉ Tết dương" }, staff);
        var overview = await GetAsync<OverviewView>($"{url}?year=2027", staff);
        var listed = await GetAsync<List<LeaveView>>(LotPayroll(lot.Id, "leave"), manager);
        var approved = await PostAsync<LeaveView>(Review(lot.Id, "leave", annual.Data!.Id), new { approve = true, note = "Đồng ý" }, manager);
        var after = await GetAsync<OverviewView>($"{url}?year=2027", staff);

        annual.Status.Should().Be(HttpStatusCode.Created, annual.Body);
        annual.Data.Days.Should().Be(6); // Monday to Saturday; Sunday is the rest day
        annual.Data.IsPaid.Should().BeTrue();
        overlapping.ErrorCode.Should().Be(PayrollMessages.LeaveOverlapCode);
        sundayOnly.ErrorCode.Should().Be(PayrollMessages.LeaveNoWorkingDayCode);
        tooLongWedding.ErrorCode.Should().Be(PayrollMessages.LeaveLimitCode);
        overBalance.ErrorCode.Should().Be(PayrollMessages.LeaveBalanceCode);
        acrossYears.Status.Should().Be(HttpStatusCode.BadRequest);
        (overview.Data!.Entitlement, overview.Data.Pending, overview.Data.Remaining).Should().Be((13m, 6m, 7m)); // 7 years of work: 13 days
        listed.Data!.Single().StaffName.Should().Be("Phạm Thị Nghỉ");
        approved.Data!.Status.Should().Be("Approved");
        (after.Data!.Used, after.Data.Pending).Should().Be((6m, 0m));
        (await Factory.WithDbAsync(db => db.ShiftAssignments.AnyAsync(a => a.Id == upcoming.Id))).Should().BeFalse();
    }

    [Fact]
    public async Task Leave_CanBeWithdrawnWhilePending_AndRejectionNeedsAReason()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        var url = $"{Staff}/leave-requests";
        var first = await PostAsync<LeaveView>(url, new { type = "Sick", fromDate = "2027-06-01", toDate = "2027-06-02", reason = "Bị cảm cúm" }, staff);
        var second = await PostAsync<LeaveView>(url, new { type = "Unpaid", fromDate = "2027-06-10", toDate = "2027-06-10", reason = "Việc gia đình" }, staff);

        var cancelled = await PostAsync<LeaveView>($"{url}/{first.Data!.Id}/cancel", null, staff);
        var cancelAgain = await PostAsync<object>($"{url}/{first.Data.Id}/cancel", null, staff);
        var notMine = await PostAsync<object>($"{url}/{second.Data!.Id}/cancel", null, NewUser("Staff"));
        var noReason = await PostAsync<object>(Review(lot.Id, "leave", second.Data.Id), new { approve = false }, manager);
        var rejected = await PostAsync<LeaveView>(Review(lot.Id, "leave", second.Data.Id), new { approve = false, note = "Thiếu người trực" }, manager);
        var unknown = await PostAsync<object>(Review(lot.Id, "leave", Guid.NewGuid()), new { approve = true }, manager);
        var offDuty = await PostAsync<object>(url, new { type = "Unpaid", fromDate = "2027-06-15", toDate = "2027-06-15", reason = "Việc riêng" }, NewUser("Staff"));
        var badYear = await GetAsync<object>($"{url}?year=1999", staff);

        first.Data.IsPaid.Should().BeFalse();
        cancelled.Data!.Status.Should().Be("Cancelled");
        cancelAgain.ErrorCode.Should().Be(PayrollMessages.RequestReviewedCode);
        notMine.ErrorCode.Should().Be(PayrollMessages.LeaveNotFoundCode);
        noReason.Status.Should().Be(HttpStatusCode.BadRequest);
        rejected.Data!.Status.Should().Be("Rejected");
        unknown.ErrorCode.Should().Be(PayrollMessages.LeaveNotFoundCode);
        offDuty.Status.Should().Be(HttpStatusCode.Forbidden);
        badYear.Status.Should().Be(HttpStatusCode.BadRequest);
        (await GetAsync<List<LeaveView>>(LotPayroll(lot.Id, "leave?status=Rejected"), manager)).Data.Should().ContainSingle();
    }

    [Fact]
    public async Task Leave_TouchingALockedPeriod_CannotBeReviewed()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        var sent = await PostAsync<LeaveView>($"{Staff}/leave-requests", new { type = "Unpaid", fromDate = "2027-07-05", toDate = "2027-07-06", reason = "Việc gia đình" }, staff);
        await Factory.WithDbAsync(async db =>
        {
            db.AttendancePeriodLocks.Add(AttendancePeriodLock.Create(lot.Id, new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 31), manager.UserId, DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });

        var review = await PostAsync<object>(Review(lot.Id, "leave", sent.Data!.Id), new { approve = true }, manager);

        review.ErrorCode.Should().Be("ATTENDANCE_PERIOD_LOCKED");
    }

    // ---- Shift swaps ----

    [Fact]
    public async Task Swap_ColleagueAccepts_ManagerApproves_AndTheShiftsChangeHands()
    {
        var (manager, lot, me) = await LotWithStaffAsync("Người Đổi");
        var colleague = NewUser("Staff");
        Factory.StaffDirectory.Add(colleague.UserId, "Đồng Nghiệp");
        Factory.Lots.PutStaff(colleague.UserId, lot.Id);
        var today = Application.Features.Shifts.ShiftFormat.VietnamToday(DateTimeOffset.UtcNow);
        var mine = await ShiftAsync(lot.Id, me.UserId, today.AddDays(3));
        var theirs = await ShiftAsync(lot.Id, colleague.UserId, today.AddDays(4));

        var candidates = await GetAsync<List<CandidateView>>($"{Staff}/shift-swaps/candidates", me);
        var created = await PostAsync<SwapView>($"{Staff}/shift-swaps",
            new { assignmentId = mine.Id, colleagueId = colleague.UserId, colleagueAssignmentId = theirs.Id, message = "Đổi giúp mình nhé" }, me);
        var busy = await PostAsync<object>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = colleague.UserId }, me);
        var tooEarly = await PostAsync<object>(Review(lot.Id, "swaps", created.Data!.Id), new { approve = true }, manager);
        var wrongParty = await PostAsync<object>($"{Staff}/shift-swaps/{created.Data.Id}/accept", null, me);
        var accepted = await PostAsync<SwapView>($"{Staff}/shift-swaps/{created.Data.Id}/accept", null, colleague);
        var approved = await PostAsync<SwapView>(Review(lot.Id, "swaps", created.Data.Id), new { approve = true }, manager);
        var swapped = await Factory.WithDbAsync(db => db.ShiftAssignments.AsNoTracking()
            .Where(a => a.Id == mine.Id || a.Id == theirs.Id).ToDictionaryAsync(a => a.Id, a => a.StaffUserId));
        var lotList = await GetAsync<List<SwapView>>(LotPayroll(lot.Id, "swaps?status=Approved"), manager);
        var myList = await GetAsync<List<SwapView>>($"{Staff}/shift-swaps", colleague);

        candidates.Data!.Single(c => c.StaffUserId == colleague.UserId).Shifts.Select(s => s.AssignmentId).Should().Contain(theirs.Id);
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        created.Data.RequesterShift!.AssignmentId.Should().Be(mine.Id);
        busy.ErrorCode.Should().Be(PayrollMessages.SwapBusyCode);
        tooEarly.ErrorCode.Should().Be(PayrollMessages.RequestReviewedCode);
        wrongParty.ErrorCode.Should().Be(PayrollMessages.SwapNotFoundCode);
        accepted.Data!.Status.Should().Be("Accepted");
        approved.Data!.Status.Should().Be("Approved");
        swapped[mine.Id].Should().Be(colleague.UserId);
        swapped[theirs.Id].Should().Be(me.UserId);
        lotList.Data!.Single().ColleagueName.Should().Be("Đồng Nghiệp");
        myList.Data.Should().ContainSingle();
    }

    [Fact]
    public async Task Swap_IsRefusedWhenItWouldOverlap_OrTheColleagueIsElsewhere_AndCanBeDeclinedOrWithdrawn()
    {
        var (manager, lot, me) = await LotWithStaffAsync();
        var colleague = NewUser("Staff");
        Factory.Lots.PutStaff(colleague.UserId, lot.Id);
        var today = Application.Features.Shifts.ShiftFormat.VietnamToday(DateTimeOffset.UtcNow);
        var mine = await ShiftAsync(lot.Id, me.UserId, today.AddDays(5));
        await ShiftAsync(lot.Id, colleague.UserId, today.AddDays(5), 10, 18); // the colleague already works that day
        var (_, otherLot, stranger) = await LotWithStaffAsync();

        var elsewhere = await PostAsync<object>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = stranger.UserId }, me);
        var unknownTheirs = await PostAsync<object>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = colleague.UserId, colleagueAssignmentId = Guid.NewGuid() }, me);
        var self = await PostAsync<object>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = me.UserId }, me);
        var handOver = await PostAsync<SwapView>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = colleague.UserId }, me);
        await PostAsync<object>($"{Staff}/shift-swaps/{handOver.Data!.Id}/accept", null, colleague);
        var overlap = await PostAsync<object>(Review(lot.Id, "swaps", handOver.Data.Id), new { approve = true }, manager);
        var rejected = await PostAsync<SwapView>(Review(lot.Id, "swaps", handOver.Data.Id), new { approve = false, note = "Trùng ca" }, manager);
        var again = await PostAsync<SwapView>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = colleague.UserId }, me);
        var declined = await PostAsync<SwapView>($"{Staff}/shift-swaps/{again.Data!.Id}/decline", null, colleague);
        var third = await PostAsync<SwapView>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = colleague.UserId }, me);
        var withdrawn = await PostAsync<SwapView>($"{Staff}/shift-swaps/{third.Data!.Id}/cancel", null, me);
        var unknown = await PostAsync<object>(Review(lot.Id, "swaps", Guid.NewGuid()), new { approve = true }, manager);

        elsewhere.ErrorCode.Should().Be(PayrollMessages.SwapInvalidCode);
        unknownTheirs.ErrorCode.Should().Be(PayrollMessages.SwapInvalidCode);
        self.ErrorCode.Should().Be(PayrollMessages.SwapInvalidCode);
        overlap.ErrorCode.Should().Be(PayrollMessages.SwapBusyCode);
        rejected.Data!.Status.Should().Be("Rejected");
        declined.Data!.Status.Should().Be("Declined");
        withdrawn.Data!.Status.Should().Be("Cancelled");
        unknown.ErrorCode.Should().Be(PayrollMessages.SwapNotFoundCode);
        otherLot.Id.Should().NotBe(lot.Id);
    }

    [Fact]
    public async Task Swap_OfAShiftThatHasStarted_IsRefused_EvenAfterTheColleagueAccepted()
    {
        var (manager, lot, me) = await LotWithStaffAsync();
        var colleague = NewUser("Staff");
        Factory.Lots.PutStaff(colleague.UserId, lot.Id);
        var today = Application.Features.Shifts.ShiftFormat.VietnamToday(DateTimeOffset.UtcNow);
        var mine = await ShiftAsync(lot.Id, me.UserId, today.AddDays(6));
        var swap = await PostAsync<SwapView>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = colleague.UserId }, me);
        await PostAsync<object>($"{Staff}/shift-swaps/{swap.Data!.Id}/accept", null, colleague);

        Factory.Clock.Set(mine.StartsAt.AddMinutes(5));
        try
        {
            var late = await PostAsync<object>(Review(lot.Id, "swaps", swap.Data.Id), new { approve = true }, manager);
            var lateCreate = await PostAsync<object>($"{Staff}/shift-swaps", new { assignmentId = mine.Id, colleagueId = colleague.UserId }, me);

            late.ErrorCode.Should().Be(PayrollMessages.SwapInvalidCode);
            lateCreate.ErrorCode.Should().Be(PayrollMessages.SwapBusyCode); // still in the accepted swap
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task SwapCandidates_AreEmptyForSomeoneOffDuty()
    {
        (await GetAsync<List<CandidateView>>($"{Staff}/shift-swaps/candidates", NewUser("Staff"))).Data.Should().BeEmpty();
    }

    [Fact]
    public async Task SwapCandidates_ListNamedColleaguesAlphabetically_ThenUnnamedOnes()
    {
        var (_, lot, me) = await LotWithStaffAsync();
        var binh = NewUser("Staff");
        var chau = NewUser("Staff");
        var unnamed = NewUser("Staff");
        Factory.StaffDirectory.Add(binh.UserId, "Trần Bình");
        Factory.StaffDirectory.Add(chau.UserId, "An Châu");
        foreach (var colleague in new[] { binh, chau, unnamed })
        {
            Factory.Lots.PutStaff(colleague.UserId, lot.Id);
        }

        var result = await GetAsync<List<CandidateNameView>>($"{Staff}/shift-swaps/candidates", me);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Select(c => c.FullName).Should().Equal("An Châu", "Trần Bình", null);
    }

    [Fact]
    public async Task OvertimeReview_OfAnUnknownRequest_IsNotFound()
    {
        var (manager, lot, _) = await LotWithStaffAsync();

        var unknown = await PostAsync<object>(Review(lot.Id, "overtime", Guid.NewGuid()), new { approve = true }, manager);

        unknown.Status.Should().Be(HttpStatusCode.NotFound);
        unknown.ErrorCode.Should().Be(PayrollMessages.OvertimeNotFoundCode);
    }

    // ---- Schedule warnings ----

    [Fact]
    public async Task Schedule_WarnsAboutShortRest_NoWeeklyRest_AndOver48Hours()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        // Week of Monday 1 Feb 2027: 07:00–19:00 every day (12 h, no break), then 22:00 on Sunday right after
        await Factory.WithDbAsync(async db =>
        {
            var day = Shift.Create(lot.Id, $"Ca dài {Tag()}", new TimeOnly(7, 0), new TimeOnly(19, 0), 0, null, DateTimeOffset.UtcNow);
            var night = Shift.Create(lot.Id, $"Ca đêm {Tag()}", new TimeOnly(22, 0), new TimeOnly(23, 0), 0, null, DateTimeOffset.UtcNow);
            db.Shifts.AddRange(day, night);
            for (var d = 1; d <= 7; d++)
            {
                db.ShiftAssignments.Add(ShiftAssignment.Create(day, staff.UserId, new DateOnly(2027, 2, d), ShiftTestData.Position(day), null, manager.UserId, DateTimeOffset.UtcNow));
            }

            db.ShiftAssignments.Add(ShiftAssignment.Create(night, staff.UserId, new DateOnly(2027, 2, 7), ShiftTestData.Position(night), null, manager.UserId, DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });

        var schedule = await GetAsync<ScheduleView>($"{ManagerBase}/{lot.Id}/schedule?from=2027-02-01&to=2027-02-07", manager);

        schedule.Status.Should().Be(HttpStatusCode.OK, schedule.Body);
        schedule.Data!.Warnings.Select(w => w.Code).Should().Contain(["SHORT_REST_BETWEEN_SHIFTS", "NO_WEEKLY_REST", "OVER_WEEKLY_HOURS"]);
        schedule.Data.Warnings.Should().OnlyContain(w => w.StaffUserId == staff.UserId && w.Message.Length > 0);
    }

    [Fact]
    public void ScheduleRules_AGoodWeek_HasNoWarning_AndAPartialWeekSkipsTheWeeklyRestCheck()
    {
        var lot = Guid.NewGuid();
        var staff = Guid.NewGuid();
        var shift = Shift.Create(lot, "Ca", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, DateTimeOffset.UtcNow);
        var week = Enumerable.Range(1, 5).Select(d => ShiftAssignment.Create(shift, staff, new DateOnly(2027, 2, d), ShiftTestData.Position(shift), null, Guid.NewGuid(), DateTimeOffset.UtcNow)).ToList();

        ScheduleRules.Check(week, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 7)).Should().BeEmpty();
        var everyDay = Enumerable.Range(1, 7).Select(d => ShiftAssignment.Create(
            Shift.Create(lot, "Dài", new TimeOnly(6, 0), new TimeOnly(22, 0), 0, null, DateTimeOffset.UtcNow), staff, new DateOnly(2027, 2, d),
            ShiftTestData.Position(shift), null, Guid.NewGuid(), DateTimeOffset.UtcNow)).ToList();
        ScheduleRules.Check(everyDay, new DateOnly(2027, 2, 3), new DateOnly(2027, 2, 7)).Should().NotContain(w => w.Kind == ScheduleWarningKind.NoWeeklyRest);
    }

    internal sealed record OvertimeView(Guid Id, string? StaffName, int Minutes, string Status, string? ReviewNote);

    internal sealed record LeaveView(Guid Id, string? StaffName, string Type, bool IsPaid, decimal Days, string Status);

    internal sealed record OverviewView(int Year, decimal Entitlement, decimal Used, decimal Pending, decimal Remaining, List<LeaveView> Requests);

    internal sealed record SwapShiftView(Guid AssignmentId);

    internal sealed record SwapView(Guid Id, string? ColleagueName, SwapShiftView? RequesterShift, string Status);

    internal sealed record CandidateView(Guid StaffUserId, List<SwapShiftView> Shifts);

    internal sealed record CandidateNameView(Guid StaffUserId, string? FullName);

    internal sealed record WarningView(Guid StaffUserId, string Code, string Message);

    internal sealed record ScheduleView(List<WarningView> Warnings);
}
