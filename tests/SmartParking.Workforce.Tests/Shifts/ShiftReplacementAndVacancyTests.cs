using System.Reflection;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Payroll;
using SmartParking.Workforce.Application.Features.Requests;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Tests.Infrastructure;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// Unit tests covering shift replacement, open vacancies, leave impact and inline replacements,
/// absence alerts, and late evaluation on <see cref="AssignmentDto"/>.
/// </summary>
public sealed class ShiftReplacementAndVacancyTests
{
    private static readonly DateTimeOffset BaseNow = new(2027, 4, 1, 1, 0, 0, TimeSpan.Zero); // 08:00 VN
    private static readonly DateOnly TargetDate = new(2027, 4, 5);

    private static ShiftAssignment MakeAssignment(
        Guid lotId,
        Guid staffUserId,
        DateOnly date,
        int startHour = 8,
        int endHour = 16,
        int breakMinutes = 0,
        string shiftName = "Ca sáng",
        string positionName = "Cổng vào")
    {
        var shift = Shift.Create(
            lotId,
            shiftName,
            new TimeOnly(startHour, 0),
            new TimeOnly(endHour, 0),
            breakMinutes,
            ShiftTestData.MiddleBreak(new TimeOnly(startHour, 0), new TimeOnly(endHour, 0), breakMinutes),
            BaseNow);
        var assignment = ShiftAssignment.Create(
            shift,
            staffUserId,
            date,
            ShiftTestData.Position(shift, positionName),
            null,
            Guid.NewGuid(),
            BaseNow);
        return WithShift(assignment, shift);
    }

    private static ShiftAssignment WithShift(ShiftAssignment assignment, Shift shift)
    {
        typeof(ShiftAssignment)
            .GetProperty(nameof(ShiftAssignment.Shift), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(assignment, shift);
        return assignment;
    }

    private static FakeTimeProvider ClockAt(DateTimeOffset now)
    {
        var clock = new FakeTimeProvider();
        clock.Set(now);
        return clock;
    }

    // ---- 1a. Replacement candidates ----

    [Fact]
    public async Task GetReplacementCandidates_NotFoundWhenMissingOrWrongLot()
    {
        var assignment = MakeAssignment(Guid.NewGuid(), Guid.NewGuid(), TargetDate);
        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByIdAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);

        var handler = new GetReplacementCandidatesHandler(
            assignments.Object,
            new FakeParkingLotGateway(),
            new FakeStaffDirectory(),
            Mock.Of<IStaffRequestRepository>());

        var actMissing = () => handler.Handle(new GetReplacementCandidatesQuery(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None);
        var actWrongLot = () => handler.Handle(new GetReplacementCandidatesQuery(Guid.NewGuid(), assignment.Id), CancellationToken.None);

        (await actMissing.Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftAssignmentNotFoundCode);
        (await actWrongLot.Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftAssignmentNotFoundCode);
    }

    [Fact]
    public async Task GetReplacementCandidates_EvaluatesAllUnavailableReasonsAndOrdersAvailableThenByName()
    {
        var lotId = Guid.NewGuid();
        var currentStaff = Guid.NewGuid();
        var availableB = Guid.NewGuid();
        var availableA = Guid.NewGuid();
        var availableUnnamed = Guid.NewGuid();
        var overlapStaff = Guid.NewGuid();
        var leaveStaff = Guid.NewGuid();
        var shortRestStaff = Guid.NewGuid();
        var overHoursStaff = Guid.NewGuid();

        var target = MakeAssignment(lotId, currentStaff, TargetDate, 6, 14, 0, "Ca sáng");

        var lots = new FakeParkingLotGateway();
        foreach (var id in new[] { currentStaff, availableB, availableA, availableUnnamed, overlapStaff, leaveStaff, shortRestStaff, overHoursStaff })
        {
            lots.PutStaff(id, lotId);
        }

        var directory = new FakeStaffDirectory();
        directory.Add(availableB, "Trần Bình");
        directory.Add(availableA, "An Châu");
        directory.Add(overlapStaff, "Cường Trùng Ca");
        directory.Add(leaveStaff, "Dũng Nghỉ Phép");
        directory.Add(shortRestStaff, "Hà Thiếu Nghỉ");
        directory.Add(overHoursStaff, "Khánh Quá Giờ");

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByIdAsync(target.Id, It.IsAny<CancellationToken>())).ReturnsAsync(target);
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(overlapStaff, target.StartsAt, target.EndsAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync([MakeAssignment(lotId, overlapStaff, TargetDate, 10, 18)]);

        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        // Short rest: worked 14:00-22:00 on TargetDate - 1, then 06:00-14:00 on TargetDate -> 8 h rest (< 12 h)
        var prevAfternoon = MakeAssignment(lotId, shortRestStaff, TargetDate.AddDays(-1), 14, 22);
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(shortRestStaff, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([prevAfternoon]);

        // Over 48h/week: already has 6 x 8h shifts in the same week (Tue..Sun), taking Mon makes 56h
        var monday = TargetDate; // 2027-04-05 is Monday
        var sixShifts = Enumerable.Range(1, 6).Select(d => MakeAssignment(lotId, overHoursStaff, monday.AddDays(d), 8, 16)).ToList();
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(overHoursStaff, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sixShifts);

        var requests = new Mock<IStaffRequestRepository>();
        requests.Setup(x => x.GetOpenLeaveOverlappingAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        requests.Setup(x => x.GetOpenLeaveOverlappingAsync(leaveStaff, TargetDate, TargetDate, It.IsAny<CancellationToken>()))
            .ReturnsAsync([LeaveRequest.Create(leaveStaff, lotId, LeaveType.Annual, TargetDate, TargetDate, 1m, "Nghỉ phép năm", BaseNow)]);

        var handler = new GetReplacementCandidatesHandler(assignments.Object, lots, directory, requests.Object);

        var result = await handler.Handle(new GetReplacementCandidatesQuery(lotId, target.Id), CancellationToken.None);

        result.Should().NotContain(c => c.StaffUserId == currentStaff);
        result.Should().HaveCount(7);
        result.Take(3).Should().OnlyContain(c => c.Available && c.Reason == null);
        result.Take(3).Select(c => c.FullName).Should().Equal("An Châu", "Trần Bình", null);

        var overlap = result.Single(c => c.StaffUserId == overlapStaff);
        overlap.Available.Should().BeFalse();
        overlap.Reason.Should().Be(ShiftMessages.ShiftOverlap);

        var leave = result.Single(c => c.StaffUserId == leaveStaff);
        leave.Available.Should().BeFalse();
        leave.Reason.Should().Be(ShiftMessages.ReplacementOnLeave);

        var shortRest = result.Single(c => c.StaffUserId == shortRestStaff);
        shortRest.Available.Should().BeFalse();
        shortRest.Reason.Should().Contain("chỉ nghỉ 8 giờ").And.Contain("Điều 109");

        var overHours = result.Single(c => c.StaffUserId == overHoursStaff);
        overHours.Available.Should().BeFalse();
        overHours.Reason.Should().Contain("56 giờ").And.Contain("Điều 105");
    }

    // ---- 1b. Replace person on a shift ----

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ReplaceValidator_RejectsBlankReason(string reason)
    {
        var result = new ReplaceShiftStaffCommandValidator().Validate(
            new ReplaceShiftStaffCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), reason, Guid.NewGuid()));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(x => x.PropertyName == nameof(ReplaceShiftStaffCommand.Reason));
    }

    [Fact]
    public void ReplaceValidator_RejectsReasonOver200CharsAfterTrim()
    {
        var result = new ReplaceShiftStaffCommandValidator().Validate(
            new ReplaceShiftStaffCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new string('a', 201), Guid.NewGuid()));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task ReplaceShiftStaff_RefusesAllInvalidCasesWithoutSavingOrNotifying()
    {
        var lotId = Guid.NewGuid();
        var oldStaff = Guid.NewGuid();
        var newStaff = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var target = MakeAssignment(lotId, oldStaff, TargetDate, 8, 16);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByIdAsync(target.Id, It.IsAny<CancellationToken>())).ReturnsAsync(target);
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var attendance = new Mock<IAttendanceRepository>();
        var logs = new Mock<IShiftReplacementLogRepository>();
        var lots = new FakeParkingLotGateway();
        lots.PutStaff(oldStaff, lotId);
        lots.PutStaff(newStaff, lotId);
        var requests = new Mock<IStaffRequestRepository>();
        requests.Setup(x => x.GetOpenLeaveOverlappingAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var uow = new Mock<IUnitOfWork>();
        var notifications = new Mock<INotificationSender>();
        var clock = ClockAt(BaseNow);

        var handler = new ReplaceShiftStaffHandler(
            assignments.Object, attendance.Object, logs.Object, lots, requests.Object, uow.Object, notifications.Object, clock);

        // 1. Started shift (now >= StartsAt)
        clock.Set(target.StartsAt);
        var startedAct = () => handler.Handle(new ReplaceShiftStaffCommand(lotId, target.Id, newStaff, "Đổi ca", managerId), CancellationToken.None);
        (await startedAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftAssignmentStartedCode);
        clock.Set(BaseNow);

        // 2. Clocked-in attendance
        var clocked = Attendance.Create(target.Id, lotId, oldStaff, target.StartsAt);
        clocked.ClockIn(target.StartsAt.AddMinutes(-5), null, null, null, false, FaceCheck.Matched, 0.99);
        attendance.Setup(x => x.GetByAssignmentIdAsync(target.Id, It.IsAny<CancellationToken>())).ReturnsAsync(clocked);
        var clockedAct = () => handler.Handle(new ReplaceShiftStaffCommand(lotId, target.Id, newStaff, "Đổi ca", managerId), CancellationToken.None);
        (await clockedAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftAssignmentStartedCode);
        attendance.Setup(x => x.GetByAssignmentIdAsync(target.Id, It.IsAny<CancellationToken>())).ReturnsAsync((Attendance?)null);

        // 3. Same staff
        var sameAct = () => handler.Handle(new ReplaceShiftStaffCommand(lotId, target.Id, oldStaff, "Đổi ca", managerId), CancellationToken.None);
        (await sameAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftSameStaffCode);

        // 4. Not active at lot
        var outsider = Guid.NewGuid();
        var outsiderAct = () => handler.Handle(new ReplaceShiftStaffCommand(lotId, target.Id, outsider, "Đổi ca", managerId), CancellationToken.None);
        (await outsiderAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.StaffNotOnLotCode);

        // 5. Overlap -> BusinessRuleException (400)
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(newStaff, target.StartsAt, target.EndsAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync([MakeAssignment(lotId, newStaff, TargetDate, 10, 18)]);
        var overlapAct = () => handler.Handle(new ReplaceShiftStaffCommand(lotId, target.Id, newStaff, "Đổi ca", managerId), CancellationToken.None);
        (await overlapAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftOverlapCode);
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(newStaff, target.StartsAt, target.EndsAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        // 6. On leave -> ReplacementOnLeave
        requests.Setup(x => x.GetOpenLeaveOverlappingAsync(newStaff, TargetDate, TargetDate, It.IsAny<CancellationToken>()))
            .ReturnsAsync([LeaveRequest.Create(newStaff, lotId, LeaveType.Annual, TargetDate, TargetDate, 1m, "Nghỉ phép", BaseNow)]);
        var leaveAct = () => handler.Handle(new ReplaceShiftStaffCommand(lotId, target.Id, newStaff, "Đổi ca", managerId), CancellationToken.None);
        (await leaveAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ReplacementOnLeaveCode);
        requests.Setup(x => x.GetOpenLeaveOverlappingAsync(newStaff, TargetDate, TargetDate, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        // 7. Rest < 12h -> SHIFT_REST_TOO_SHORT
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(newStaff, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([MakeAssignment(lotId, newStaff, TargetDate.AddDays(-1), 21, 23)]);
        var restAct = () => handler.Handle(new ReplaceShiftStaffCommand(lotId, target.Id, newStaff, "Đổi ca", managerId), CancellationToken.None);
        (await restAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftRestTooShortCode);

        // 8. > 48h/week -> SHIFT_WEEK_TOO_LONG
        var sixShifts = Enumerable.Range(1, 6).Select(d => MakeAssignment(lotId, newStaff, TargetDate.AddDays(d), 8, 16)).ToList();
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(newStaff, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sixShifts);
        var weekAct = () => handler.Handle(new ReplaceShiftStaffCommand(lotId, target.Id, newStaff, "Đổi ca", managerId), CancellationToken.None);
        (await weekAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftWeekTooLongCode);

        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        logs.Verify(x => x.AddAsync(It.IsAny<ShiftReplacementLog>(), It.IsAny<CancellationToken>()), Times.Never);
        notifications.Verify(x => x.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ReplaceShiftStaff_Success_ReassignsSavesLogAndNotifiesBothStaff()
    {
        var lotId = Guid.NewGuid();
        var oldStaff = Guid.NewGuid();
        var newStaff = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var target = MakeAssignment(lotId, oldStaff, TargetDate, 8, 16, shiftName: "Ca sáng");

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByIdAsync(target.Id, It.IsAny<CancellationToken>())).ReturnsAsync(target);
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(newStaff, target.StartsAt, target.EndsAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(newStaff, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        ShiftReplacementLog? savedLog = null;
        var logs = new Mock<IShiftReplacementLogRepository>();
        logs.Setup(x => x.AddAsync(It.IsAny<ShiftReplacementLog>(), It.IsAny<CancellationToken>()))
            .Callback<ShiftReplacementLog, CancellationToken>((l, _) => savedLog = l)
            .Returns(Task.CompletedTask);

        var lots = new FakeParkingLotGateway();
        lots.PutStaff(newStaff, lotId);
        var requests = new Mock<IStaffRequestRepository>();
        requests.Setup(x => x.GetOpenLeaveOverlappingAsync(newStaff, TargetDate, TargetDate, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var uow = new Mock<IUnitOfWork>();
        var sent = new List<NotificationMessage>();
        var notifications = new Mock<INotificationSender>();
        notifications.Setup(x => x.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((m, _) => sent.Add(m))
            .Returns(Task.CompletedTask);

        var handler = new ReplaceShiftStaffHandler(
            assignments.Object,
            Mock.Of<IAttendanceRepository>(),
            logs.Object,
            lots,
            requests.Object,
            uow.Object,
            notifications.Object,
            ClockAt(BaseNow));

        var dto = await handler.Handle(
            new ReplaceShiftStaffCommand(lotId, target.Id, newStaff, "  Nhân viên bận đột xuất  ", managerId),
            CancellationToken.None);

        dto.StaffUserId.Should().Be(newStaff);
        target.StaffUserId.Should().Be(newStaff);
        savedLog.Should().NotBeNull();
        savedLog!.FromStaffUserId.Should().Be(oldStaff);
        savedLog.ToStaffUserId.Should().Be(newStaff);
        savedLog.Reason.Should().Be("Nhân viên bận đột xuất");
        savedLog.ChangedBy.Should().Be(managerId);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        sent.Should().HaveCount(2);
        sent[0].UserId.Should().Be(oldStaff);
        sent[0].Category.Should().Be("Shift");
        sent[0].Body.Should().Be("Bạn đã được đổi khỏi ca Ca sáng ngày 05/04");
        sent[0].LinkUrl.Should().Be("/staff/shifts");
        sent[0].DedupKey.Should().Be($"workforce-replace-{savedLog.Id}-old");

        sent[1].UserId.Should().Be(newStaff);
        sent[1].Category.Should().Be("Shift");
        sent[1].Body.Should().Be("Bạn được xếp ca thay: Ca sáng ngày 05/04 (08:00-16:00)");
        sent[1].LinkUrl.Should().Be("/staff/shifts");
        sent[1].DedupKey.Should().Be($"workforce-replace-{savedLog.Id}-new");
    }

    // ---- 2. Vacancies ----

    [Fact]
    public void ShiftVacancy_DomainTransitions_EnforceOpenState()
    {
        var assignment = MakeAssignment(Guid.NewGuid(), Guid.NewGuid(), TargetDate, shiftName: "Ca chiều");
        var managerId = Guid.NewGuid();
        var vacancy = ShiftVacancy.FromAssignment(assignment, "Ca chiều", VacancyReason.Removed, null, managerId, BaseNow);

        vacancy.Status.Should().Be(VacancyStatus.Open);
        vacancy.ShiftName.Should().Be("Ca chiều");
        vacancy.FormerStaffUserId.Should().Be(assignment.StaffUserId);

        var filledAssignmentId = Guid.NewGuid();
        vacancy.Fill(filledAssignmentId, managerId, BaseNow.AddMinutes(5));
        vacancy.Status.Should().Be(VacancyStatus.Filled);
        vacancy.FilledAssignmentId.Should().Be(filledAssignmentId);

        FluentActions.Invoking(() => vacancy.Fill(Guid.NewGuid(), managerId, BaseNow)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => vacancy.Dismiss(managerId, BaseNow)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task RemoveShiftAssignment_KeepVacancyTrue_CreatesVacancy_AndFalseDoesNot()
    {
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var assignment = MakeAssignment(lotId, Guid.NewGuid(), TargetDate, shiftName: "Ca tối");

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByIdAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);
        var corrections = new Mock<IAttendanceCorrectionRepository>();
        corrections.Setup(x => x.ExistsForAssignmentAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var vacancies = new Mock<IShiftVacancyRepository>();
        var uow = new Mock<IUnitOfWork>();
        var handler = new RemoveShiftAssignmentHandler(
            assignments.Object, Mock.Of<IAttendanceRepository>(), vacancies.Object, uow.Object, ClockAt(BaseNow), corrections.Object);

        await handler.Handle(new RemoveShiftAssignmentCommand(lotId, assignment.Id, KeepVacancy: false, managerId), CancellationToken.None);
        vacancies.Verify(x => x.AddAsync(It.IsAny<ShiftVacancy>(), It.IsAny<CancellationToken>()), Times.Never);

        ShiftVacancy? created = null;
        vacancies.Setup(x => x.AddAsync(It.IsAny<ShiftVacancy>(), It.IsAny<CancellationToken>()))
            .Callback<ShiftVacancy, CancellationToken>((v, _) => created = v)
            .Returns(Task.CompletedTask);

        await handler.Handle(new RemoveShiftAssignmentCommand(lotId, assignment.Id, KeepVacancy: true, managerId), CancellationToken.None);

        created.Should().NotBeNull();
        created!.Reason.Should().Be(VacancyReason.Removed);
        created.ShiftName.Should().Be("Ca tối");
        created.LeaveRequestId.Should().BeNull();
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    /// <summary>
    /// Verifies that removing an unstarted assignment that already has an attendance correction
    /// is rejected with HTTP 400 (<see cref="BusinessRuleException"/>) without modifying state.
    /// </summary>
    [Fact]
    public async Task RemoveShiftAssignment_WhenAttendanceCorrectionExists_ThrowsBusinessRuleException400()
    {
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var assignment = MakeAssignment(lotId, Guid.NewGuid(), TargetDate, shiftName: "Ca sáng");

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByIdAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);
        var attendance = new Mock<IAttendanceRepository>();
        attendance.Setup(x => x.GetByAssignmentIdAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync((Attendance?)null);
        var corrections = new Mock<IAttendanceCorrectionRepository>();
        corrections.Setup(x => x.ExistsForAssignmentAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var vacancies = new Mock<IShiftVacancyRepository>();
        var uow = new Mock<IUnitOfWork>();

        var handler = new RemoveShiftAssignmentHandler(
            assignments.Object, attendance.Object, vacancies.Object, uow.Object, ClockAt(BaseNow), corrections.Object);

        var act = () => handler.Handle(
            new RemoveShiftAssignmentCommand(lotId, assignment.Id, KeepVacancy: true, managerId),
            CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.Kind.Should().Be(SmartParking.Shared.Contracts.Errors.ErrorKind.BadRequest);
        ex.ErrorCode.Should().Be(ShiftMessages.ShiftAssignmentHasCorrectionCode);
        ex.Message.Should().Be(ShiftMessages.ShiftAssignmentHasCorrection);
        vacancies.Verify(x => x.AddAsync(It.IsAny<ShiftVacancy>(), It.IsAny<CancellationToken>()), Times.Never);
        assignments.Verify(x => x.Remove(It.IsAny<ShiftAssignment>()), Times.Never);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetLotSchedule_IncludesOpenVacanciesWithFormerStaffNames()
    {
        var lotId = Guid.NewGuid();
        var formerLeave = Guid.NewGuid();
        var formerRemoved = Guid.NewGuid();
        var vLeave = ShiftVacancy.FromAssignment(
            MakeAssignment(lotId, formerLeave, TargetDate, shiftName: "Ca sáng"), "Ca sáng", VacancyReason.Leave, Guid.NewGuid(), Guid.NewGuid(), BaseNow);
        var vRemoved = ShiftVacancy.FromAssignment(
            MakeAssignment(lotId, formerRemoved, TargetDate.AddDays(1), shiftName: "Ca chiều"), "Ca chiều", VacancyReason.Removed, null, Guid.NewGuid(), BaseNow);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByLotAndDateRangeAsync(lotId, TargetDate, TargetDate.AddDays(6), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var vacancies = new Mock<IShiftVacancyRepository>();
        vacancies.Setup(x => x.GetOpenByLotAndDateRangeAsync(lotId, TargetDate, TargetDate.AddDays(6), It.IsAny<CancellationToken>()))
            .ReturnsAsync([vLeave, vRemoved]);
        var directory = new FakeStaffDirectory();
        directory.Add(formerLeave, "Nguyễn Văn Nghỉ");

        var attendance = new Mock<IAttendanceRepository>();
        attendance.Setup(x => x.GetByAssignmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var handler = new GetLotScheduleHandler(
            assignments.Object,
            vacancies.Object,
            attendance.Object,
            new FakeParkingLotGateway(),
            directory,
            ClockAt(BaseNow));

        var schedule = await handler.Handle(new GetLotScheduleQuery(lotId, TargetDate, TargetDate.AddDays(6)), CancellationToken.None);

        schedule.Vacancies.Should().HaveCount(2);
        schedule.Vacancies[0].Reason.Should().Be("Leave");
        schedule.Vacancies[0].ReasonText.Should().Be("nghỉ phép");
        schedule.Vacancies[0].FormerStaffName.Should().Be("Nguyễn Văn Nghỉ");
        schedule.Vacancies[1].Reason.Should().Be("Removed");
        schedule.Vacancies[1].ReasonText.Should().Be("bị gỡ khỏi ca");
        schedule.Vacancies[1].FormerStaffName.Should().BeNull();
    }

    [Fact]
    public async Task VacancyCandidates_Fill_And_Dismiss_HandleValidAndErrorPaths()
    {
        var lotId = Guid.NewGuid();
        var formerStaff = Guid.NewGuid();
        var newStaff = Guid.NewGuid();
        var managerId = Guid.NewGuid();

        var shift = Shift.Create(lotId, "Ca sáng", new TimeOnly(8, 0), new TimeOnly(16, 0), 30, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 30), BaseNow);
        var sourceAssignment = WithShift(ShiftAssignment.Create(shift, formerStaff, TargetDate, ShiftTestData.Position(shift, "Cổng vào"), null, managerId, BaseNow), shift);
        var openVacancy = ShiftVacancy.FromAssignment(sourceAssignment, shift.Name, VacancyReason.Leave, Guid.NewGuid(), managerId, BaseNow);

        var closedVacancy = ShiftVacancy.FromAssignment(sourceAssignment, shift.Name, VacancyReason.Removed, null, managerId, BaseNow);
        closedVacancy.Dismiss(managerId, BaseNow);

        var vacancies = new Mock<IShiftVacancyRepository>();
        vacancies.Setup(x => x.GetByIdAsync(openVacancy.Id, It.IsAny<CancellationToken>())).ReturnsAsync(openVacancy);
        vacancies.Setup(x => x.GetByIdAsync(closedVacancy.Id, It.IsAny<CancellationToken>())).ReturnsAsync(closedVacancy);

        var shifts = new Mock<IShiftRepository>();
        shifts.Setup(x => x.GetByIdAsync(shift.Id, It.IsAny<CancellationToken>())).ReturnsAsync(shift);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var lots = new FakeParkingLotGateway();
        lots.PutStaff(formerStaff, lotId);
        lots.PutStaff(newStaff, lotId);
        var directory = new FakeStaffDirectory();
        directory.Add(newStaff, "Lê Thay Ca");
        var requests = new Mock<IStaffRequestRepository>();
        requests.Setup(x => x.GetOpenLeaveOverlappingAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        // Candidates: 404, 400 closed, and success excluding former staff
        var candidatesHandler = new GetVacancyCandidatesHandler(
            vacancies.Object, shifts.Object, assignments.Object, lots, directory, requests.Object);

        (await FluentActions.Invoking(() => candidatesHandler.Handle(new GetVacancyCandidatesQuery(lotId, Guid.NewGuid()), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be(ShiftMessages.VacancyNotFoundCode);

        (await FluentActions.Invoking(() => candidatesHandler.Handle(new GetVacancyCandidatesQuery(lotId, closedVacancy.Id), CancellationToken.None))
            .Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.VacancyClosedCode);

        var candidates = await candidatesHandler.Handle(new GetVacancyCandidatesQuery(lotId, openVacancy.Id), CancellationToken.None);
        candidates.Should().ContainSingle(c => c.StaffUserId == newStaff && c.Available);
        candidates.Should().NotContain(c => c.StaffUserId == formerStaff);

        // Fill: closed -> 400, started -> 400, success -> creates assignment, marks Filled, notifies
        var uow = new Mock<IUnitOfWork>();
        var notifications = new Mock<INotificationSender>();
        var clock = ClockAt(BaseNow);
        var fillHandler = new FillVacancyHandler(
            vacancies.Object, shifts.Object, assignments.Object, lots, requests.Object, uow.Object, notifications.Object, clock);

        (await FluentActions.Invoking(() => fillHandler.Handle(new FillVacancyCommand(lotId, closedVacancy.Id, newStaff, managerId), CancellationToken.None))
            .Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.VacancyClosedCode);

        clock.Set(openVacancy.StartsAt);
        (await FluentActions.Invoking(() => fillHandler.Handle(new FillVacancyCommand(lotId, openVacancy.Id, newStaff, managerId), CancellationToken.None))
            .Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftAssignmentStartedCode);
        clock.Set(BaseNow);

        ShiftAssignment? addedAssignment = null;
        assignments.Setup(x => x.AddAsync(It.IsAny<ShiftAssignment>(), It.IsAny<CancellationToken>()))
            .Callback<ShiftAssignment, CancellationToken>((a, _) => addedAssignment = a)
            .Returns(Task.CompletedTask);

        var filledDto = await fillHandler.Handle(new FillVacancyCommand(lotId, openVacancy.Id, newStaff, managerId), CancellationToken.None);

        filledDto.StaffUserId.Should().Be(newStaff);
        addedAssignment.Should().NotBeNull();
        openVacancy.Status.Should().Be(VacancyStatus.Filled);
        openVacancy.FilledAssignmentId.Should().Be(addedAssignment!.Id);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        notifications.Verify(x => x.SendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == newStaff &&
                m.Category == "Shift" &&
                m.LinkUrl == "/staff/shifts" &&
                m.DedupKey == $"workforce-vacancy-{openVacancy.Id}-filled" &&
                m.Body == "Bạn được xếp ca thay: Ca sáng ngày 05/04 (08:00-16:00)"),
            It.IsAny<CancellationToken>()), Times.Once);

        // Dismiss: 404, 400 closed, success
        var dismissUow = new Mock<IUnitOfWork>();
        var openToDismiss = ShiftVacancy.FromAssignment(sourceAssignment, shift.Name, VacancyReason.Removed, null, managerId, BaseNow);
        vacancies.Setup(x => x.GetByIdAsync(openToDismiss.Id, It.IsAny<CancellationToken>())).ReturnsAsync(openToDismiss);
        var dismissHandler = new DismissVacancyHandler(vacancies.Object, dismissUow.Object, clock);

        (await FluentActions.Invoking(() => dismissHandler.Handle(new DismissVacancyCommand(lotId, Guid.NewGuid(), managerId), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be(ShiftMessages.VacancyNotFoundCode);
        (await FluentActions.Invoking(() => dismissHandler.Handle(new DismissVacancyCommand(lotId, openVacancy.Id, managerId), CancellationToken.None))
            .Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.VacancyClosedCode);

        await dismissHandler.Handle(new DismissVacancyCommand(lotId, openToDismiss.Id, managerId), CancellationToken.None);
        openToDismiss.Status.Should().Be(VacancyStatus.Dismissed);
        dismissUow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // ---- 3. Leave approval impact & inline replacements ----

    [Fact]
    public async Task LeaveImpact_MatchesExactShiftsThatApprovalRemovesAndVacates()
    {
        var lotId = Guid.NewGuid();
        var otherLotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var leave = LeaveRequest.Create(staffId, lotId, LeaveType.Annual, TargetDate, TargetDate.AddDays(3), 4m, "Về quê", BaseNow);

        // Day 0: already started -> excluded
        var started = MakeAssignment(lotId, staffId, TargetDate, 6, 14);
        // Day 1: unstarted, but clocked in early -> excluded
        var clockedInShift = MakeAssignment(lotId, staffId, TargetDate.AddDays(1), 8, 16);
        var clockedInAtt = Attendance.Create(clockedInShift.Id, lotId, staffId, clockedInShift.StartsAt);
        clockedInAtt.ClockIn(clockedInShift.StartsAt.AddMinutes(-5), null, null, null, false, FaceCheck.Matched, 0.98);
        // Day 1: another lot -> excluded
        var otherLotShift = MakeAssignment(otherLotId, staffId, TargetDate.AddDays(1), 16, 22);
        // Day 2: unstarted, not clocked in -> INCLUDED
        var impacted1 = MakeAssignment(lotId, staffId, TargetDate.AddDays(2), 8, 16, shiftName: "Ca ngày");
        // Day 3: unstarted, not clocked in -> INCLUDED
        var impacted2 = MakeAssignment(lotId, staffId, TargetDate.AddDays(3), 14, 22, shiftName: "Ca chiều");

        var now = started.StartsAt.AddMinutes(5);
        var clock = ClockAt(now);

        var requests = new Mock<IStaffRequestRepository>();
        requests.Setup(x => x.GetLeaveAsync(leave.Id, It.IsAny<CancellationToken>())).ReturnsAsync(leave);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(staffId, leave.FromDate, leave.ToDate, It.IsAny<CancellationToken>()))
            .ReturnsAsync([started, clockedInShift, otherLotShift, impacted1, impacted2]);

        var attendances = new Mock<IAttendanceRepository>();
        attendances.Setup(x => x.GetByAssignmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([clockedInAtt]);

        var impactHandler = new GetLeaveImpactHandler(requests.Object, assignments.Object, attendances.Object, clock);
        var impact = await impactHandler.Handle(new GetLeaveImpactQuery(lotId, leave.Id), CancellationToken.None);

        impact.Select(x => x.AssignmentId).Should().Equal(impacted1.Id, impacted2.Id);
        impact[0].ShiftName.Should().Be("Ca ngày");
        impact[0].WorkDate.Should().Be("2027-04-07");

        // Now approve without replacements -> removes exactly the impacted shifts and creates Leave vacancies
        IReadOnlyCollection<ShiftVacancy>? addedVacancies = null;
        var vacancies = new Mock<IShiftVacancyRepository>();
        vacancies.Setup(x => x.AddRangeAsync(It.IsAny<IReadOnlyCollection<ShiftVacancy>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyCollection<ShiftVacancy>, CancellationToken>((v, _) => addedVacancies = v)
            .Returns(Task.CompletedTask);
        var notifications = new Mock<INotificationSender>();
        var uow = new Mock<IUnitOfWork>();

        var reviewHandler = new ReviewLeaveHandler(
            requests.Object,
            assignments.Object,
            attendances.Object,
            Mock.Of<IAttendancePeriodLockRepository>(),
            new FakeParkingLotGateway(),
            vacancies.Object,
            Mock.Of<IShiftReplacementLogRepository>(),
            notifications.Object,
            uow.Object,
            clock);

        var reviewed = await reviewHandler.Handle(new ReviewLeaveCommand(lotId, leave.Id, true, managerId, "Đồng ý"), CancellationToken.None);

        reviewed.Status.Should().Be("Approved");
        assignments.Verify(x => x.Remove(impacted1), Times.Once);
        assignments.Verify(x => x.Remove(impacted2), Times.Once);
        assignments.Verify(x => x.Remove(It.Is<ShiftAssignment>(a => a.Id != impacted1.Id && a.Id != impacted2.Id)), Times.Never);

        addedVacancies.Should().NotBeNull().And.HaveCount(2);
        addedVacancies!.Should().OnlyContain(v => v.Reason == VacancyReason.Leave && v.LeaveRequestId == leave.Id);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        notifications.Verify(x => x.SendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == staffId &&
                m.DedupKey == $"workforce-leave-{leave.Id}-approved" &&
                m.Body == "Đơn nghỉ 05/04-08/04 đã được duyệt"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReviewLeave_WithReplacements_ReassignsListedAndVacatesRest_AndRollsBackOnError()
    {
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var replacementStaff = Guid.NewGuid();
        var managerId = Guid.NewGuid();

        var leave = LeaveRequest.Create(staffId, lotId, LeaveType.Annual, TargetDate, TargetDate.AddDays(1), 2m, "Nghỉ việc gia đình", BaseNow);
        var shift1 = MakeAssignment(lotId, staffId, TargetDate, 8, 16, shiftName: "Ca 1");
        var shift2 = MakeAssignment(lotId, staffId, TargetDate.AddDays(1), 8, 16, shiftName: "Ca 2");

        var requests = new Mock<IStaffRequestRepository>();
        requests.Setup(x => x.GetLeaveAsync(leave.Id, It.IsAny<CancellationToken>())).ReturnsAsync(leave);
        requests.Setup(x => x.GetOpenLeaveOverlappingAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(staffId, leave.FromDate, leave.ToDate, It.IsAny<CancellationToken>()))
            .ReturnsAsync([shift1, shift2]);
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(replacementStaff, It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        assignments.Setup(x => x.GetByStaffAndDateRangeAsync(replacementStaff, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var attendances = new Mock<IAttendanceRepository>();
        attendances.Setup(x => x.GetByAssignmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var lots = new FakeParkingLotGateway();
        lots.PutStaff(replacementStaff, lotId);

        var vacancies = new Mock<IShiftVacancyRepository>();
        IReadOnlyCollection<ShiftVacancy>? createdVacancies = null;
        vacancies.Setup(x => x.AddRangeAsync(It.IsAny<IReadOnlyCollection<ShiftVacancy>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyCollection<ShiftVacancy>, CancellationToken>((v, _) => createdVacancies = v)
            .Returns(Task.CompletedTask);

        var logs = new Mock<IShiftReplacementLogRepository>();
        ShiftReplacementLog? savedLog = null;
        logs.Setup(x => x.AddAsync(It.IsAny<ShiftReplacementLog>(), It.IsAny<CancellationToken>()))
            .Callback<ShiftReplacementLog, CancellationToken>((l, _) => savedLog = l)
            .Returns(Task.CompletedTask);

        var sent = new List<NotificationMessage>();
        var notifications = new Mock<INotificationSender>();
        notifications.Setup(x => x.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((m, _) => sent.Add(m))
            .Returns(Task.CompletedTask);

        var uow = new Mock<IUnitOfWork>();
        var handler = new ReviewLeaveHandler(
            requests.Object,
            assignments.Object,
            attendances.Object,
            Mock.Of<IAttendancePeriodLockRepository>(),
            lots,
            vacancies.Object,
            logs.Object,
            notifications.Object,
            uow.Object,
            ClockAt(BaseNow));

        // 1. Not-affected assignment ID -> 400 LEAVE_REPLACEMENT_NOT_AFFECTED, nothing saved
        var notAffected = () => handler.Handle(
            new ReviewLeaveCommand(lotId, leave.Id, true, managerId, null, [new LeaveReplacement(Guid.NewGuid(), replacementStaff)]),
            CancellationToken.None);
        (await notAffected.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(PayrollMessages.LeaveReplacementNotAffectedCode);
        leave.Status.Should().Be(RequestStatus.Pending);

        // 2. Replacement has overlap -> 400 SHIFT_OVERLAP, whole approval fails, nothing saved or notified
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(replacementStaff, shift1.StartsAt, shift1.EndsAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync([MakeAssignment(lotId, replacementStaff, TargetDate, 10, 18)]);
        var refused = () => handler.Handle(
            new ReviewLeaveCommand(lotId, leave.Id, true, managerId, null, [new LeaveReplacement(shift1.Id, replacementStaff)]),
            CancellationToken.None);
        (await refused.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ShiftMessages.ShiftOverlapCode);
        leave.Status.Should().Be(RequestStatus.Pending);
        shift1.StaffUserId.Should().Be(staffId);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        notifications.Verify(x => x.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);

        // 3. Valid replacement for shift1 only -> shift1 reassigned + logged, shift2 removed + vacated, both notified
        assignments.Setup(x => x.GetByStaffAndTimeRangeAsync(replacementStaff, shift1.StartsAt, shift1.EndsAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var approved = await handler.Handle(
            new ReviewLeaveCommand(lotId, leave.Id, true, managerId, "OK", [new LeaveReplacement(shift1.Id, replacementStaff)]),
            CancellationToken.None);

        approved.Status.Should().Be("Approved");
        shift1.StaffUserId.Should().Be(replacementStaff);
        savedLog.Should().NotBeNull();
        savedLog!.Reason.Should().Be("Thay ca nghỉ phép");
        assignments.Verify(x => x.Remove(shift2), Times.Once);
        assignments.Verify(x => x.Remove(shift1), Times.Never);
        createdVacancies.Should().ContainSingle().Which.ShiftName.Should().Be("Ca 2");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        sent.Should().HaveCount(2);
        sent.Should().Contain(m => m.UserId == staffId && m.DedupKey == $"workforce-leave-{leave.Id}-approved");
        sent.Should().Contain(m => m.UserId == replacementStaff && m.DedupKey == $"workforce-replace-{savedLog.Id}-new");
    }

    [Fact]
    public async Task ReviewLeave_Reject_IgnoresReplacementsAndNotifiesStaff()
    {
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var leave = LeaveRequest.Create(staffId, lotId, LeaveType.Annual, TargetDate, TargetDate, 1m, "Nghỉ phép", BaseNow);

        var requests = new Mock<IStaffRequestRepository>();
        requests.Setup(x => x.GetLeaveAsync(leave.Id, It.IsAny<CancellationToken>())).ReturnsAsync(leave);
        var notifications = new Mock<INotificationSender>();
        var uow = new Mock<IUnitOfWork>();

        var handler = new ReviewLeaveHandler(
            requests.Object,
            Mock.Of<IShiftAssignmentRepository>(),
            Mock.Of<IAttendanceRepository>(),
            Mock.Of<IAttendancePeriodLockRepository>(),
            new FakeParkingLotGateway(),
            Mock.Of<IShiftVacancyRepository>(),
            Mock.Of<IShiftReplacementLogRepository>(),
            notifications.Object,
            uow.Object,
            ClockAt(BaseNow));

        var result = await handler.Handle(
            new ReviewLeaveCommand(lotId, leave.Id, false, managerId, "Thiếu người", [new LeaveReplacement(Guid.NewGuid(), Guid.NewGuid())]),
            CancellationToken.None);

        result.Status.Should().Be("Rejected");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        notifications.Verify(x => x.SendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == staffId &&
                m.DedupKey == $"workforce-leave-{leave.Id}-rejected" &&
                m.Body == "Đơn nghỉ 05/04-05/04 bị từ chối: Thiếu người"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    // ---- 4. Absence alert & AssignmentDto.IsMissingClockIn ----

    [Fact]
    public async Task SendAbsenceAlerts_AlertsManagerOncePerKeyAndSkipsClockedInInsideGraceAndNoManagerLots()
    {
        var managerA = Guid.NewGuid();
        var staffLate1 = Guid.NewGuid();
        var staffLate2 = Guid.NewGuid();
        var staffClockedIn = Guid.NewGuid();
        var staffInsideGrace = Guid.NewGuid();
        var staffNoManager = Guid.NewGuid();

        var lots = new FakeParkingLotGateway();
        var lotA = lots.AddLot(managerA);
        var lotNoManager = lots.AddLot(managerId: null);

        var directory = new FakeStaffDirectory();
        directory.Add(staffLate1, "Nguyễn Văn Trễ");
        directory.Add(staffLate2, "Trần Thị Muộn");

        // Now = 08:20 VN (01:20 UTC) on TargetDate
        var now = new DateTimeOffset(2027, 4, 5, 1, 20, 0, TimeSpan.Zero);

        // Late 1: starts 08:00 VN -> 20 min late (>= 15m grace, <= 2h lookback), no clock-in -> ALERT
        var late1 = MakeAssignment(lotA.Id, staffLate1, TargetDate, 8, 16, shiftName: "Ca sáng");
        // Late 2: same lot, starts 08:00 VN -> ALERT (also checks lot summary caching)
        var late2 = MakeAssignment(lotA.Id, staffLate2, TargetDate, 8, 16, shiftName: "Ca sáng");
        // Clocked in -> SKIP
        var clockedShift = MakeAssignment(lotA.Id, staffClockedIn, TargetDate, 8, 16);
        var clockedAtt = Attendance.Create(clockedShift.Id, lotA.Id, staffClockedIn, clockedShift.StartsAt);
        clockedAtt.ClockIn(clockedShift.StartsAt, null, null, null, false, FaceCheck.Matched, 0.99);
        // Inside grace: starts 08:10 VN -> only 10m late (< 15m) -> SKIP
        var insideGrace = MakeAssignment(lotA.Id, staffInsideGrace, TargetDate, 8, 16);
        typeof(ShiftAssignment).GetProperty(nameof(ShiftAssignment.StartsAt))!
            .SetValue(insideGrace, now.AddMinutes(-10));
        // Already over: 05:00-08:00 VN, ended before now -> SKIP
        var ended = MakeAssignment(lotA.Id, Guid.NewGuid(), TargetDate, 5, 8);
        // Lot without manager -> SKIP
        var noManagerShift = MakeAssignment(lotNoManager.Id, staffNoManager, TargetDate, 8, 16);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetStartedInWindowAsync(It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([late1, late2, clockedShift, insideGrace, ended, noManagerShift]);

        var attendances = new Mock<IAttendanceRepository>();
        attendances.Setup(x => x.GetByAssignmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([clockedAtt]);

        var lotsSpy = new Mock<IParkingLotGateway>();
        lotsSpy.Setup(x => x.GetSummaryAsync(lotA.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lotA);
        lotsSpy.Setup(x => x.GetSummaryAsync(lotNoManager.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lotNoManager);

        var sent = new List<NotificationMessage>();
        var notifications = new Mock<INotificationSender>();
        notifications.Setup(x => x.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((m, _) => sent.Add(m))
            .Returns(Task.CompletedTask);

        var handler = new SendAbsenceAlertsHandler(
            assignments.Object, attendances.Object, lotsSpy.Object, directory, notifications.Object);

        var count = await handler.Handle(new SendAbsenceAlertsCommand(now, GraceMinutes: 15), CancellationToken.None);

        count.Should().Be(2);
        sent.Should().HaveCount(2);
        sent[0].UserId.Should().Be(managerA);
        sent[0].Category.Should().Be("Shift");
        sent[0].Title.Should().Be("Nhân viên chưa chấm công vào ca");
        sent[0].Body.Should().Be("Nguyễn Văn Trễ chưa chấm công ca Ca sáng (08:00) hôm nay, đã trễ 20 phút.");
        sent[0].LinkUrl.Should().Be("/manager/shifts");
        sent[0].DedupKey.Should().Be($"workforce-absent-{late1.Id}");
        sent[1].DedupKey.Should().Be($"workforce-absent-{late2.Id}");

        // Lot summary fetched once per lot inside one run
        lotsSpy.Verify(x => x.GetSummaryAsync(lotA.Id, It.IsAny<CancellationToken>()), Times.Once);
        lotsSpy.Verify(x => x.GetSummaryAsync(lotNoManager.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void AssignmentDto_IsMissingClockIn_IsTrueBetween15MinutesAfterStartAndEndWhenNotClockedIn()
    {
        var assignment = MakeAssignment(Guid.NewGuid(), Guid.NewGuid(), TargetDate, 8, 16);

        AssignmentDto.From(assignment, "Ca sáng", null, assignment.StartsAt.AddMinutes(14)).IsMissingClockIn.Should().BeFalse();

        var lateDto = AssignmentDto.From(assignment, "Ca sáng", null, assignment.StartsAt.AddMinutes(15));
        lateDto.IsMissingClockIn.Should().BeTrue();
        lateDto.IsLate.Should().BeFalse("IsLate stays clocked-in-late only");
        lateDto.Phase.Should().Be("Open");

        var absentDto = AssignmentDto.From(assignment, "Ca sáng", null, assignment.EndsAt);
        absentDto.IsMissingClockIn.Should().BeFalse();
        absentDto.Phase.Should().Be("Absent");
    }
}
