using System.Net;
using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Services;
using SmartParking.Workforce.Persistence.Seed;
using SmartParking.Workforce.Tests.Infrastructure;
using SmartParking.Workforce.Tests.Payroll;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// The 12-hour rest between shifts (labour code art. 109) and the 48 normal hours a week (art. 105) are enforced when
/// a manager assigns shifts and when staff swap them; the demo rosters respect them too.
/// </summary>
[Collection(WorkforceApiCollection.Name)]
public sealed class ScheduleRestRuleTests : PayrollApiTestBase
{
    private const string Staff = "/api/v1/staff";

    /// <summary>
    /// Creates the test class.
    /// </summary>
    /// <param name="factory">The shared API host.</param>
    public ScheduleRestRuleTests(WorkforceApiFactory factory) : base(factory) { }

    private static readonly Guid Person = Guid.NewGuid();
    private static readonly DateOnly Monday = new(2027, 3, 1);

    /// <summary>
    /// A shift assignment that is not saved.
    /// </summary>
    /// <param name="date">Work date.</param>
    /// <param name="start">Start hour.</param>
    /// <param name="end">End hour (earlier than the start for a night shift).</param>
    /// <param name="breakMinutes">Unpaid break.</param>
    /// <returns>The assignment.</returns>
    private static ShiftAssignment At(DateOnly date, int start, int end, int breakMinutes = 0)
    {
        var shift = Shift.Create(Guid.NewGuid(), "Ca", new TimeOnly(start, 0), new TimeOnly(end, 0), breakMinutes, null, DateTimeOffset.UtcNow);
        return ShiftAssignment.Create(shift, Person, date, ShiftTestData.Position(shift), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
    }

    // ---- Domain rules ----

    [Fact]
    public void CheckChange_AnAfternoonBeforeAMorning_LeavesOnly8HoursOfRest()
    {
        var afternoon = At(Monday, 14, 22);
        var morning = At(Monday.AddDays(1), 6, 14);

        var problems = ScheduleRules.CheckChange(Person, [afternoon, morning], new HashSet<Guid> { morning.Id });

        problems.Should().ContainSingle().Which.Should().Be(
            new ScheduleWarning(Person, ScheduleWarningKind.ShortRestBetweenShifts, Monday.AddDays(1), 8m));
    }

    [Fact]
    public void CheckChange_ExactlyTwelveHours_AnOverlap_AndAnOldProblemElsewhere_AreAllowed()
    {
        var night = At(Monday, 19, 2);
        var nextAfternoon = At(Monday.AddDays(1), 14, 22);
        var overlapping = At(Monday.AddDays(1), 15, 20);
        var oldAfternoon = At(Monday.AddDays(3), 14, 22);
        var oldMorning = At(Monday.AddDays(4), 6, 14);

        ScheduleRules.CheckChange(Person, [night, nextAfternoon], new HashSet<Guid> { nextAfternoon.Id }).Should().BeEmpty();
        ScheduleRules.CheckChange(Person, [nextAfternoon, overlapping], new HashSet<Guid> { overlapping.Id }).Should().BeEmpty();
        ScheduleRules.CheckChange(Person, [night, nextAfternoon, oldAfternoon, oldMorning], new HashSet<Guid> { nextAfternoon.Id })
            .Should().BeEmpty("the short rest of 4–5 March does not touch the shift being added");
    }

    [Fact]
    public void CheckChange_Counts48HoursAsTheMost_AndFlagsTheWeekThatGoesOver()
    {
        var sixDays = Enumerable.Range(0, 6).Select(d => At(Monday.AddDays(d), 7, 15)).ToList();
        var sunday = At(Monday.AddDays(6), 7, 15);

        ScheduleRules.CheckChange(Person, sixDays, sixDays.Select(s => s.Id).ToHashSet()).Should().BeEmpty("6 × 8 h is exactly 48 h");
        ScheduleRules.CheckChange(Person, [.. sixDays, sunday], new HashSet<Guid> { sunday.Id }).Should().ContainSingle().Which.Should().Be(
            new ScheduleWarning(Person, ScheduleWarningKind.OverWeeklyHours, Monday, 56m));
        ScheduleRules.CheckChange(Person, [.. sixDays, sunday], new HashSet<Guid> { At(Monday.AddDays(14), 7, 15).Id })
            .Should().BeEmpty("a change in another week leaves this one alone");
    }

    [Fact]
    public void ChangeWindow_CoversTheDayBeforeAndWholeWeeks_AndNeedsAShift()
    {
        var wednesday = At(Monday.AddDays(2), 8, 16);
        var nextTuesday = At(Monday.AddDays(8), 8, 16);

        ScheduleRules.ChangeWindow([wednesday, nextTuesday]).Should().Be((Monday.AddDays(-1), Monday.AddDays(14)));
        FluentActions.Invoking(() => ScheduleRules.ChangeWindow([])).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Describe_NamesThePersonTheDateAndTheLaw()
    {
        var rest = new ScheduleWarning(Person, ScheduleWarningKind.ShortRestBetweenShifts, new DateOnly(2027, 3, 2), 8m);
        var week = new ScheduleWarning(Person, ScheduleWarningKind.OverWeeklyHours, Monday, 56m);

        ScheduleGuard.Describe(null, rest).Should().Be(
            "chỉ nghỉ 8 giờ trước ca ngày 02/03/2027, luật yêu cầu ít nhất 12 giờ giữa hai ca (Điều 109 Bộ luật Lao động).");
        ScheduleGuard.Describe("Staff 4", week).Should().Be(
            "Staff 4: tuần từ 01/03/2027 sẽ có 56 giờ làm, vượt 48 giờ/tuần (Điều 105 Bộ luật Lao động). Giờ vượt cần đăng ký làm thêm giờ.");
    }

    // ---- Demo rosters ----

    [Fact]
    public void DemoRosters_KeepEveryWorkingTimeRule_OverThreeWeeks()
    {
        var templates = DemoScheduleSeeder.Shifts
            .Select(s => Shift.Create(Guid.NewGuid(), s.Name, s.Start, s.End, s.BreakMinutes, null, DateTimeOffset.UtcNow))
            .ToList();
        var underground = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList();
        var outdoor = Enumerable.Range(0, 2).Select(_ => Guid.NewGuid()).ToList();
        var shifts = new List<ShiftAssignment>();
        for (var day = 0; day < 21; day++)
        {
            var date = Monday.AddDays(day);
            void Add(IReadOnlyList<int[]> plan, List<Guid> staff)
            {
                for (var s = 0; s < plan.Count; s++)
                {
                    shifts.AddRange(plan[s].Select(i => ShiftAssignment.Create(
                        templates[s], staff[i], date, ShiftTestData.Position(templates[s]), null, Guid.NewGuid(), DateTimeOffset.UtcNow)));
                }
            }

            Add(DemoScheduleSeeder.Roster(day, underground.Count), underground);
            Add(DemoScheduleSeeder.OutdoorRoster(date), outdoor);
        }

        ScheduleRules.Check(shifts, Monday, Monday.AddDays(20)).Should().BeEmpty();
        shifts.Where(s => s.StaffUserId == outdoor[1] && s.WorkDate.DayOfWeek == DayOfWeek.Wednesday)
            .Should().HaveCount(3).And.OnlyContain(s => s.ShiftId == templates[2].Id, "the second outdoor person still works nights");
    }

    // ---- Manager assignments ----

    /// <summary>
    /// Saves a shift template of a lot.
    /// </summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="start">Start hour.</param>
    /// <param name="end">End hour.</param>
    /// <returns>The shift id and a position id of the lot.</returns>
    private async Task<(Guid ShiftId, Guid PositionId)> TemplateAsync(Guid lotId, int start, int end) =>
        await Factory.WithDbAsync(async db =>
        {
            var shift = Shift.Create(lotId, $"Ca {Tag()}", new TimeOnly(start, 0), new TimeOnly(end, 0), 0, null, DateTimeOffset.UtcNow);
            db.Shifts.Add(shift);
            await db.SaveChangesAsync();
            return (shift.Id, await ShiftTestData.EnsurePositionIdAsync(db, lotId));
        });

    /// <summary>
    /// Assigns a shift template on some dates through the API.
    /// </summary>
    /// <param name="manager">The manager.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="template">The template and position.</param>
    /// <param name="staffId">The person.</param>
    /// <param name="dates">The work dates.</param>
    /// <returns>The API result.</returns>
    private Task<ApiResult<object>> AssignAsync(TestUser manager, Guid lotId, (Guid ShiftId, Guid PositionId) template, Guid staffId, params DateOnly[] dates) =>
        PostAsync<object>($"{ManagerBase}/{lotId}/schedule", new
        {
            shiftId = template.ShiftId,
            staffUserId = staffId,
            dates = dates.Select(d => d.ToString("yyyy-MM-dd")).ToArray(),
            positionId = template.PositionId,
            note = "Kiểm tra giờ nghỉ"
        }, manager);

    private static DateOnly InAMonth => ShiftFormat.VietnamToday(DateTimeOffset.UtcNow).AddDays(30);

    [Fact]
    public async Task Assign_AMorningAfterAnAfternoon_IsRefused_AndNothingIsSaved()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        var afternoon = await TemplateAsync(lot.Id, 14, 22);
        var morning = await TemplateAsync(lot.Id, 6, 14);
        var day = InAMonth;

        var first = await AssignAsync(manager, lot.Id, afternoon, staff.UserId, day);
        var tooSoon = await AssignAsync(manager, lot.Id, morning, staff.UserId, day.AddDays(1), day.AddDays(3));
        var later = await AssignAsync(manager, lot.Id, morning, staff.UserId, day.AddDays(3));
        var saved = await Factory.WithDbAsync(db => db.ShiftAssignments.CountAsync(a => a.StaffUserId == staff.UserId));

        first.Status.Should().Be(HttpStatusCode.Created, first.Body);
        tooSoon.Status.Should().Be(HttpStatusCode.BadRequest, tooSoon.Body);
        tooSoon.ErrorCode.Should().Be(ShiftMessages.ShiftRestTooShortCode);
        tooSoon.Message.Should().Contain("chỉ nghỉ 8 giờ").And.Contain(day.AddDays(1).ToString("dd/MM/yyyy"));
        later.Status.Should().Be(HttpStatusCode.Created, later.Body);
        saved.Should().Be(2, "the refused batch adds none of its dates");
    }

    [Fact]
    public async Task Assign_ASeventhLongDay_IsRefusedForGoingOver48Hours()
    {
        var (manager, lot, staff) = await LotWithStaffAsync();
        var day = await TemplateAsync(lot.Id, 7, 15);
        var today = ShiftFormat.VietnamToday(DateTimeOffset.UtcNow);
        var monday = today.AddDays(35 - ((int)today.DayOfWeek + 6) % 7);

        var six = await AssignAsync(manager, lot.Id, day, staff.UserId, Enumerable.Range(0, 6).Select(monday.AddDays).ToArray());
        var seventh = await AssignAsync(manager, lot.Id, day, staff.UserId, monday.AddDays(6));

        six.Status.Should().Be(HttpStatusCode.Created, six.Body);
        seventh.Status.Should().Be(HttpStatusCode.BadRequest, seventh.Body);
        seventh.ErrorCode.Should().Be(ShiftMessages.ShiftWeekTooLongCode);
        seventh.Message.Should().Contain("56 giờ").And.Contain("Điều 105");
    }

    // ---- Swaps ----

    /// <summary>
    /// Saves a shift of a person at a lot.
    /// </summary>
    /// <param name="lotId">The lot.</param>
    /// <param name="staffId">The person.</param>
    /// <param name="date">The work date.</param>
    /// <param name="start">Start hour.</param>
    /// <param name="end">End hour.</param>
    /// <returns>The shift.</returns>
    private async Task<ShiftAssignment> ShiftAsync(Guid lotId, Guid staffId, DateOnly date, int start, int end)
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

    /// <summary>
    /// A lot with two staff on it.
    /// </summary>
    /// <returns>The manager, the lot, the requester and the colleague.</returns>
    private async Task<(TestUser Manager, Guid LotId, TestUser Me, TestUser Colleague)> TwoStaffAsync()
    {
        var (manager, lot, me) = await LotWithStaffAsync("Người Đổi");
        var colleague = NewUser("Staff");
        Factory.StaffDirectory.Add(colleague.UserId, "Đồng Nghiệp");
        Factory.Lots.PutStaff(colleague.UserId, lot.Id);
        return (manager, lot.Id, me, colleague);
    }

    [Fact]
    public async Task SwapRequest_ThatLeavesTheColleagueTooLittleRest_IsRefusedWithTheirName()
    {
        var (_, lotId, me, colleague) = await TwoStaffAsync();
        var day = InAMonth;
        await ShiftAsync(lotId, colleague.UserId, day, 14, 22);
        var myMorning = await ShiftAsync(lotId, me.UserId, day.AddDays(1), 6, 14);

        var refused = await PostAsync<object>($"{Staff}/shift-swaps", new { assignmentId = myMorning.Id, colleagueId = colleague.UserId }, me);

        refused.Status.Should().Be(HttpStatusCode.BadRequest, refused.Body);
        refused.ErrorCode.Should().Be(ShiftMessages.ShiftRestTooShortCode);
        refused.Message.Should().StartWith("Đồng Nghiệp: chỉ nghỉ 8 giờ");
    }

    [Fact]
    public async Task SwapRequest_ThatLeavesTheRequesterTooLittleRest_NamesThemAsBạn()
    {
        var (_, lotId, me, colleague) = await TwoStaffAsync();
        var day = InAMonth;
        await ShiftAsync(lotId, me.UserId, day, 14, 22);
        var mine = await ShiftAsync(lotId, me.UserId, day.AddDays(2), 8, 16);
        var theirMorning = await ShiftAsync(lotId, colleague.UserId, day.AddDays(1), 6, 14);

        var refused = await PostAsync<object>($"{Staff}/shift-swaps",
            new { assignmentId = mine.Id, colleagueId = colleague.UserId, colleagueAssignmentId = theirMorning.Id }, me);

        refused.ErrorCode.Should().Be(ShiftMessages.ShiftRestTooShortCode);
        refused.Message.Should().StartWith("Bạn: chỉ nghỉ 8 giờ");
    }

    [Fact]
    public async Task Swap_IsCheckedAgainWhenAccepted_AndWhenApproved()
    {
        var (manager, lotId, me, colleague) = await TwoStaffAsync();
        var day = InAMonth;
        var first = await ShiftAsync(lotId, me.UserId, day.AddDays(1), 6, 14);
        var second = await ShiftAsync(lotId, me.UserId, day.AddDays(5), 6, 14);
        var toAccept = await PostAsync<IdView>($"{Staff}/shift-swaps", new { assignmentId = first.Id, colleagueId = colleague.UserId }, me);
        var toApprove = await PostAsync<IdView>($"{Staff}/shift-swaps", new { assignmentId = second.Id, colleagueId = colleague.UserId }, me);
        var accepted = await PostAsync<object>($"{Staff}/shift-swaps/{toApprove.Data!.Id}/accept", null, colleague);

        // The colleague is then given evening shifts right before both mornings
        await ShiftAsync(lotId, colleague.UserId, day, 14, 22);
        await ShiftAsync(lotId, colleague.UserId, day.AddDays(4), 14, 22);
        var acceptLate = await PostAsync<object>($"{Staff}/shift-swaps/{toAccept.Data!.Id}/accept", null, colleague);
        var approveLate = await PostAsync<object>(LotPayroll(lotId, $"swaps/{toApprove.Data.Id}/review"), new { approve = true }, manager);
        var owner = await Factory.WithDbAsync(db => db.ShiftAssignments.AsNoTracking().Where(a => a.Id == second.Id).Select(a => a.StaffUserId).SingleAsync());

        accepted.Status.Should().Be(HttpStatusCode.OK, accepted.Body);
        acceptLate.ErrorCode.Should().Be(ShiftMessages.ShiftRestTooShortCode);
        acceptLate.Message.Should().StartWith("Bạn: chỉ nghỉ 8 giờ");
        approveLate.ErrorCode.Should().Be(ShiftMessages.ShiftRestTooShortCode);
        approveLate.Message.Should().StartWith("Đồng Nghiệp: chỉ nghỉ 8 giờ");
        owner.Should().Be(me.UserId, "a refused approval moves nothing");
    }

    internal sealed record IdView(Guid Id);
}
