using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Common.Models;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Tests.Infrastructure;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// Unit tests for manager attendance summary math, CSV formatting, time window rules, and handler logic.
/// </summary>
public class ManagerAttendanceSummaryMathTests
{
    [Fact]
    public void Summarize_CalculatesWorkedNightLateEarlyAbsentMissingAndPendingCounts()
    {
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var staffA = Guid.NewGuid();
        var staffB = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

        var dayShift = Shift.Create(lotId, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), createdAt);
        var nightShift = Shift.Create(lotId, "Ca đêm", new TimeOnly(22, 0), new TimeOnly(6, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(22, 0), new TimeOnly(6, 0), 60), createdAt);

        // Staff A:
        // 1) Daytime shift on 2026-11-02: clocked in 10m late (08:10 VN), clocked out 20m early (15:40 VN), PendingReview
        //    Duration = 450m - 60m break = 390 worked minutes, 0 night minutes.
        var assignA1 = ShiftAssignment.Create(dayShift, staffA, new DateOnly(2026, 11, 2), ShiftTestData.Position(dayShift, "Trực quầy"), null, managerId, createdAt);
        var attA1 = Attendance.Create(assignA1.Id, lotId, staffA, assignA1.StartsAt);
        attA1.ClockIn(assignA1.StartsAt.AddMinutes(10), null, null, null, true, FaceCheck.NotChecked, null);
        attA1.ClockOut(assignA1.EndsAt.AddMinutes(-20), null, null, null, true, FaceCheck.NotChecked, null);

        // 2) Overnight shift on 2026-11-02 (22:00 -> 06:00 VN): clocked in on time, clocked out on time, AutoApproved
        //    Duration = 480m - 60m break = 420 worked minutes, 480 night minutes (22:00-06:00 VN).
        var assignA2 = ShiftAssignment.Create(nightShift, staffA, new DateOnly(2026, 11, 2), ShiftTestData.Position(nightShift, "Tuần tra bãi"), null, managerId, createdAt);
        var attA2 = Attendance.Create(assignA2.Id, lotId, staffA, assignA2.StartsAt);
        attA2.ClockIn(assignA2.StartsAt, 10.7m, 106.6m, 15, false, FaceCheck.Matched, 0.99);
        attA2.ClockOut(assignA2.EndsAt, 10.7m, 106.6m, 15, false, FaceCheck.Matched, 0.99);

        // Staff B:
        // 1) Absent on 2026-11-02 (no attendance row)
        var assignB1 = ShiftAssignment.Create(dayShift, staffB, new DateOnly(2026, 11, 2), ShiftTestData.Position(dayShift, "Cổng vào"), null, managerId, createdAt);

        // 2) Missing clock-out on 2026-11-03 (clocked in, no clock-out, evaluated > 2h after shift end, Approved)
        var assignB2 = ShiftAssignment.Create(dayShift, staffB, new DateOnly(2026, 11, 3), ShiftTestData.Position(dayShift, "Cổng ra"), null, managerId, createdAt);
        var attB2 = Attendance.Create(assignB2.Id, lotId, staffB, assignB2.StartsAt);
        attB2.ClockIn(assignB2.StartsAt, 10.7m, 106.6m, 10, false, FaceCheck.Matched, 0.98);

        var evaluateNow = assignB2.EndsAt.AddHours(3);
        var assignments = new[] { assignA1, assignA2, assignB1, assignB2 };
        var attendances = new Dictionary<Guid, Attendance>
        {
            [assignA1.Id] = attA1,
            [assignA2.Id] = attA2,
            [assignB2.Id] = attB2
        };
        var names = new Dictionary<Guid, string?>
        {
            [staffA] = "Nguyễn Văn A",
            [staffB] = "Trần Thị B"
        };

        var summary = GetAttendanceSummaryHandler.Summarize(assignments, attendances, names, evaluateNow);

        summary.Should().HaveCount(2);

        var rowA = summary.Single(s => s.StaffUserId == staffA);
        rowA.FullName.Should().Be("Nguyễn Văn A");
        rowA.Shifts.Should().Be(2);
        rowA.WorkedMinutes.Should().Be(390 + 420);
        rowA.NightMinutes.Should().Be(480);
        rowA.LateCount.Should().Be(1);
        rowA.EarlyLeaveCount.Should().Be(1);
        rowA.AbsentCount.Should().Be(0);
        rowA.MissingClockOutCount.Should().Be(0);
        rowA.PendingCount.Should().Be(1);

        var rowB = summary.Single(s => s.StaffUserId == staffB);
        rowB.FullName.Should().Be("Trần Thị B");
        rowB.Shifts.Should().Be(2);
        rowB.WorkedMinutes.Should().Be(0);
        rowB.NightMinutes.Should().Be(0);
        rowB.LateCount.Should().Be(0);
        rowB.EarlyLeaveCount.Should().Be(0);
        rowB.AbsentCount.Should().Be(1);
        rowB.MissingClockOutCount.Should().Be(1);
        rowB.PendingCount.Should().Be(0);
    }

    [Fact]
    public void BuildCsvBytes_EmitsUtf8BomVietnameseHeaderAndFormattedHours()
    {
        var staffId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var rows = new List<StaffAttendanceSummaryDto>
        {
            new(staffId, "Nguyễn Văn A", Shifts: 2, WorkedMinutes: 450, NightMinutes: 480, LateCount: 1, EarlyLeaveCount: 0, AbsentCount: 1, MissingClockOutCount: 0, PendingCount: 1)
        };

        var bytes = ExportAttendanceSummaryCsvHandler.BuildCsvBytes(rows);

        bytes.Length.Should().BeGreaterThan(3);

        // Also cover null FullName fallback branch
        var nullNameBytes = ExportAttendanceSummaryCsvHandler.BuildCsvBytes([new(staffId, null, 0, 0, 0, 0, 0, 0, 0, 0)]);
        Encoding.UTF8.GetString(nullNameBytes, 3, nullNameBytes.Length - 3).Should().Contain("\"\",");
        bytes[0].Should().Be(0xEF);
        bytes[1].Should().Be(0xBB);
        bytes[2].Should().Be(0xBF);

        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        var lines = text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);

        lines.Should().HaveCount(2);
        lines[0].Should().Be("Mã nhân viên,Họ tên,Số ca,Giờ làm,Giờ đêm,Đi trễ,Về sớm,Vắng,Thiếu giờ ra,Chờ duyệt");
        lines[1].Should().Be($"\"{staffId}\",\"Nguyễn Văn A\",\"2\",\"7.50\",\"8.00\",\"1\",\"0\",\"1\",\"0\",\"1\"");
    }

    [Fact]
    public void ValidateEditableTimes_EnforcesAllowedWindowAndOrder()
    {
        var lotId = Guid.NewGuid();
        var shift = Shift.Create(lotId, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(shift, Guid.NewGuid(), new DateOnly(2026, 11, 2), ShiftTestData.Position(shift, "Trực quầy"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);

        // Exactly on boundaries (-2h and +4h) succeeds
        var valid = () => ManagerAttendanceRules.ValidateEditableTimes(
            assignment,
            assignment.StartsAt.AddHours(-2),
            assignment.EndsAt.AddHours(4));
        valid.Should().NotThrow();

        // Outside -2h
        var tooEarly = () => ManagerAttendanceRules.ValidateEditableTimes(
            assignment,
            assignment.StartsAt.AddHours(-2).AddMinutes(-1),
            assignment.EndsAt);
        tooEarly.Should().Throw<BusinessRuleException>()
            .Which.ErrorCode.Should().Be(ShiftMessages.AttendanceTimeInvalidCode);

        // Outside +4h
        var tooLate = () => ManagerAttendanceRules.ValidateEditableTimes(
            assignment,
            assignment.StartsAt,
            assignment.EndsAt.AddHours(4).AddMinutes(1));
        tooLate.Should().Throw<BusinessRuleException>()
            .Which.ErrorCode.Should().Be(ShiftMessages.AttendanceTimeInvalidCode);

        // ClockIn > ClockOut
        var reversed = () => ManagerAttendanceRules.ValidateEditableTimes(
            assignment,
            assignment.EndsAt,
            assignment.StartsAt);
        reversed.Should().Throw<BusinessRuleException>()
            .Which.ErrorCode.Should().Be(ShiftMessages.AttendanceTimeInvalidCode);
    }

    [Fact]
    public async Task EditAttendanceHandler_CreatesMissingAttendance_WritesChangeLog_AndRejectsLockedPeriod()
    {
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var workDate = new DateOnly(2026, 11, 2);
        var shift = Shift.Create(lotId, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(shift, staffId, workDate, ShiftTestData.Position(shift, "Trực quầy"), null, managerId, DateTimeOffset.UtcNow);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByIdAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);

        Attendance? savedAttendance = null;
        var attendances = new Mock<IAttendanceRepository>();
        attendances.Setup(x => x.GetByAssignmentIdAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => savedAttendance);
        attendances.Setup(x => x.AddAsync(It.IsAny<Attendance>(), It.IsAny<CancellationToken>()))
            .Callback<Attendance, CancellationToken>((a, _) => savedAttendance = a)
            .Returns(Task.CompletedTask);

        AttendanceChangeLog? savedLog = null;
        var changeLogs = new Mock<IAttendanceChangeLogRepository>();
        changeLogs.Setup(x => x.AddAsync(It.IsAny<AttendanceChangeLog>(), It.IsAny<CancellationToken>()))
            .Callback<AttendanceChangeLog, CancellationToken>((l, _) => savedLog = l)
            .Returns(Task.CompletedTask);

        var corrections = new Mock<IAttendanceCorrectionRepository>();
        var locks = new Mock<IAttendancePeriodLockRepository>();
        var isLocked = false;
        locks.Setup(x => x.IsLockedAsync(lotId, workDate, It.IsAny<CancellationToken>())).ReturnsAsync(() => isLocked);

        var directory = new FakeStaffDirectory();
        directory.Add(staffId, "Lê Văn C", "0901234567");

        var uow = new Mock<IUnitOfWork>();
        var clock = new FakeTimeProvider();
        clock.Set(assignment.EndsAt.AddHours(1));

        var audited = new List<AuditEntry>();
        var audit = new Mock<IAuditTrail>();
        audit.Setup(a => a.Record(It.IsAny<AuditEntry>())).Callback<AuditEntry>(audited.Add);

        var handler = new EditAttendanceHandler(
            assignments.Object,
            attendances.Object,
            changeLogs.Object,
            corrections.Object,
            locks.Object,
            directory,
            uow.Object,
            clock,
            audit.Object);

        var dto = await handler.Handle(
            new EditAttendanceCommand(lotId, assignment.Id, assignment.StartsAt, assignment.EndsAt, "Bổ sung chấm công", managerId),
            CancellationToken.None);

        dto.ReviewStatus.Should().Be("Approved");
        dto.WorkedMinutes.Should().Be(420);
        dto.FullName.Should().Be("Lê Văn C");
        savedAttendance.Should().NotBeNull();
        savedLog.Should().NotBeNull();
        savedLog!.Source.Should().Be(AttendanceChangeSource.ManagerEdit);
        savedLog.Reason.Should().Be("Bổ sung chấm công");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        var entry = audited.Should().ContainSingle().Subject;
        entry.Action.Should().Be(AuditActions.AttendanceEdit);
        entry.LotId.Should().Be(lotId);
        entry.Reason.Should().Be("Bổ sung chấm công");

        isLocked = true;
        var lockedAct = () => handler.Handle(
            new EditAttendanceCommand(lotId, assignment.Id, assignment.StartsAt, assignment.EndsAt, "Sửa khi đã khóa", managerId),
            CancellationToken.None);
        (await lockedAct.Should().ThrowAsync<BusinessRuleException>())
            .Which.ErrorCode.Should().Be(ShiftMessages.AttendancePeriodLockedCode);
    }

    [Fact]
    public async Task ApproveCorrectionAndLockHandlers_EnforceBusinessRules()
    {
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var workDate = new DateOnly(2026, 11, 2);
        var shift = Shift.Create(lotId, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(shift, staffId, workDate, ShiftTestData.Position(shift, "Trực quầy"), null, managerId, DateTimeOffset.UtcNow);
        var correction = AttendanceCorrection.Create(
            assignment.Id,
            staffId,
            lotId,
            assignment.StartsAt,
            assignment.EndsAt,
            "Quên chấm công",
            DateTimeOffset.UtcNow);

        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.Setup(x => x.GetByIdAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);
        assignments.Setup(x => x.GetByLotAndDateRangeAsync(lotId, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);

        Attendance? savedAttendance = null;
        var attendances = new Mock<IAttendanceRepository>();
        attendances.Setup(x => x.GetByAssignmentIdAsync(assignment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => savedAttendance);
        attendances.Setup(x => x.GetByAssignmentIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => savedAttendance == null ? [] : [savedAttendance]);
        attendances.Setup(x => x.AddAsync(It.IsAny<Attendance>(), It.IsAny<CancellationToken>()))
            .Callback<Attendance, CancellationToken>((a, _) => savedAttendance = a)
            .Returns(Task.CompletedTask);

        AttendanceChangeLog? savedLog = null;
        var changeLogs = new Mock<IAttendanceChangeLogRepository>();
        changeLogs.Setup(x => x.AddAsync(It.IsAny<AttendanceChangeLog>(), It.IsAny<CancellationToken>()))
            .Callback<AttendanceChangeLog, CancellationToken>((l, _) => savedLog = l)
            .Returns(Task.CompletedTask);

        var corrections = new Mock<IAttendanceCorrectionRepository>();
        corrections.Setup(x => x.GetByIdAsync(correction.Id, It.IsAny<CancellationToken>())).ReturnsAsync(correction);
        corrections.Setup(x => x.GetByLotAndStatusAsync(lotId, CorrectionStatus.Pending, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => correction.Status == CorrectionStatus.Pending ? [correction] : []);

        var locks = new Mock<IAttendancePeriodLockRepository>();
        var directory = new FakeStaffDirectory();
        var uow = new Mock<IUnitOfWork>();
        var clock = new FakeTimeProvider();

        var lockHandler = new LockAttendancePeriodHandler(
            locks.Object,
            assignments.Object,
            attendances.Object,
            corrections.Object,
            uow.Object,
            clock);

        // Lock fails while correction is Pending -> ATTENDANCE_PENDING_REVIEW
        var pendingLockAct = () => lockHandler.Handle(
            new LockAttendancePeriodCommand(lotId, workDate, workDate, managerId),
            CancellationToken.None);
        (await pendingLockAct.Should().ThrowAsync<BusinessRuleException>())
            .Which.ErrorCode.Should().Be(ShiftMessages.AttendancePendingReviewCode);

        // Approve correction -> applies times and writes CorrectionApproved log
        var approveHandler = new ApproveCorrectionHandler(
            corrections.Object,
            assignments.Object,
            attendances.Object,
            changeLogs.Object,
            locks.Object,
            directory,
            uow.Object,
            clock);

        var approvedDto = await approveHandler.Handle(
            new ApproveCorrectionCommand(lotId, correction.Id, "Đồng ý", managerId),
            CancellationToken.None);
        approvedDto.Status.Should().Be("Approved");
        savedAttendance.Should().NotBeNull();
        savedAttendance!.ReviewStatus.Should().Be(AttendanceReviewStatus.Approved);
        savedLog.Should().NotBeNull();
        savedLog!.Source.Should().Be(AttendanceChangeSource.CorrectionApproved);

        // Second review -> CORRECTION_ALREADY_REVIEWED
        var secondReviewAct = () => approveHandler.Handle(
            new ApproveCorrectionCommand(lotId, correction.Id, "Lần 2", managerId),
            CancellationToken.None);
        (await secondReviewAct.Should().ThrowAsync<BusinessRuleException>())
            .Which.ErrorCode.Should().Be(ShiftMessages.CorrectionAlreadyReviewedCode);

        // Lock now succeeds
        var lockDto = await lockHandler.Handle(
            new LockAttendancePeriodCommand(lotId, workDate, workDate, managerId),
            CancellationToken.None);
        lockDto.From.Should().Be("2026-11-02");
        lockDto.To.Should().Be("2026-11-02");
    }
}

/// <summary>
/// Integration tests for <c>/api/v1/manager/parking-lots/{lotId}/attendance</c>.
/// </summary>
[Collection(WorkforceApiCollection.Name)]
public class ManagerAttendanceApiTests : WorkforceApiTestBase
{
    public ManagerAttendanceApiTests(WorkforceApiFactory factory) : base(factory)
    {
    }

    private static string AttendanceUrl(Guid lotId, string suffix = "") =>
        $"{ManagerBase}/{lotId}/attendance{suffix}";

    private Guid NewStaff(string name, string? phone = "0900000111")
    {
        var id = Guid.NewGuid();
        Factory.StaffDirectory.Add(id, name, phone, isActive: true, role: "Staff");
        return id;
    }

    [Fact]
    public async Task Board_FiltersPendingLateAbsentAndMissingRows()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staffPending = NewStaff($"NV Chờ duyệt {Tag()}");
        var staffLate = NewStaff($"NV Đi trễ {Tag()}");
        var staffAbsent = NewStaff($"NV Vắng {Tag()}");
        var staffMissing = NewStaff($"NV Thiếu giờ ra {Tag()}");

        var workDate = new DateOnly(2026, 11, 2);
        var createdAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

        var ids = await Factory.WithDbAsync(async db =>
        {
            var shift = Shift.Create(lot.Id, "Ca sáng", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), createdAt);
            await db.Shifts.AddAsync(shift);

            var aPending = ShiftAssignment.Create(shift, staffPending, workDate, ShiftTestData.Position(shift, "Trực quầy"), null, manager.UserId, createdAt);
            var aLate = ShiftAssignment.Create(shift, staffLate, workDate, ShiftTestData.Position(shift, "Cổng vào"), null, manager.UserId, createdAt);
            var aAbsent = ShiftAssignment.Create(shift, staffAbsent, workDate, ShiftTestData.Position(shift, "Cổng ra"), null, manager.UserId, createdAt);
            var aMissing = ShiftAssignment.Create(shift, staffMissing, workDate, ShiftTestData.Position(shift, "Tuần tra bãi"), null, manager.UserId, createdAt);
            await db.ShiftAssignments.AddRangeAsync(aPending, aLate, aAbsent, aMissing);

            // 1) Pending: outside geofence -> PendingReview, on time
            var attPending = Attendance.Create(aPending.Id, lot.Id, staffPending, aPending.StartsAt);
            attPending.ClockIn(aPending.StartsAt, null, null, null, outsideGeofence: true, FaceCheck.Matched, 0.99);
            attPending.ClockOut(aPending.EndsAt, null, null, null, outsideGeofence: false, FaceCheck.Matched, 0.99);

            // 2) Late: 15 min late, inside geofence & face Matched -> AutoApproved
            var attLate = Attendance.Create(aLate.Id, lot.Id, staffLate, aLate.StartsAt);
            attLate.ClockIn(aLate.StartsAt.AddMinutes(15), 10.7m, 106.6m, 10, outsideGeofence: false, FaceCheck.Matched, 0.99);
            attLate.ClockOut(aLate.EndsAt, 10.7m, 106.6m, 10, outsideGeofence: false, FaceCheck.Matched, 0.99);

            // 3) MissingClockOut: clocked in on time, not clocked out, AutoApproved
            var attMissing = Attendance.Create(aMissing.Id, lot.Id, staffMissing, aMissing.StartsAt);
            attMissing.ClockIn(aMissing.StartsAt, 10.7m, 106.6m, 10, outsideGeofence: false, FaceCheck.Matched, 0.99);

            await db.Attendances.AddRangeAsync(attPending, attLate, attMissing);
            await db.SaveChangesAsync();

            return (aPending.Id, aLate.Id, aAbsent.Id, aMissing.Id, aMissing.EndsAt);
        });

        try
        {
            // Set clock to 3 hours after the shift ended so aAbsent is Absent and aMissing is MissingClockOut
            Factory.Clock.Set(ids.EndsAt.AddHours(3));

            var all = await GetAsync<PagedResult<AttendanceRowDto>>(
                AttendanceUrl(lot.Id, "?from=2026-11-02&to=2026-11-02&status=all"),
                manager);
            all.Status.Should().Be(HttpStatusCode.OK, all.Body);
            all.Data!.Items.Should().HaveCount(4);
            all.Data.TotalCount.Should().Be(4);

            var secondPage = await GetAsync<PagedResult<AttendanceRowDto>>(
                AttendanceUrl(lot.Id, "?from=2026-11-02&to=2026-11-02&status=all&page=2&pageSize=3"),
                manager);
            secondPage.Data!.Items.Should().ContainSingle();
            secondPage.Data.TotalPages.Should().Be(2);
            secondPage.Data.Items[0].AssignmentId.Should().Be(all.Data.Items[3].AssignmentId);

            var pending = await GetAsync<PagedResult<AttendanceRowDto>>(
                AttendanceUrl(lot.Id, "?from=2026-11-02&to=2026-11-02&status=pending"),
                manager);
            pending.Status.Should().Be(HttpStatusCode.OK, pending.Body);
            pending.Data!.Items.Select(r => r.AssignmentId).Should().Equal(ids.Item1);
            pending.Data!.Items[0].ReviewStatus.Should().Be("PendingReview");

            var late = await GetAsync<PagedResult<AttendanceRowDto>>(
                AttendanceUrl(lot.Id, "?from=2026-11-02&to=2026-11-02&status=late"),
                manager);
            late.Status.Should().Be(HttpStatusCode.OK, late.Body);
            late.Data!.Items.Select(r => r.AssignmentId).Should().Equal(ids.Item2);
            late.Data!.Items[0].IsLate.Should().BeTrue();
            late.Data!.Items[0].LateMinutes.Should().Be(15);

            var absent = await GetAsync<PagedResult<AttendanceRowDto>>(
                AttendanceUrl(lot.Id, "?from=2026-11-02&to=2026-11-02&status=absent"),
                manager);
            absent.Status.Should().Be(HttpStatusCode.OK, absent.Body);
            absent.Data!.Items.Select(r => r.AssignmentId).Should().Equal(ids.Item3);
            absent.Data!.Items[0].Phase.Should().Be("Absent");

            var missing = await GetAsync<PagedResult<AttendanceRowDto>>(
                AttendanceUrl(lot.Id, "?from=2026-11-02&to=2026-11-02&status=missing"),
                manager);
            missing.Status.Should().Be(HttpStatusCode.OK, missing.Body);
            missing.Data!.Items.Select(r => r.AssignmentId).Should().Equal(ids.Item4);
            missing.Data!.Items[0].Phase.Should().Be("MissingClockOut");
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task EditAttendance_CreatesRowWhenMissing_WritesChangeLog_SetsApproved_RequiresReason_AndRejectsLockedPeriod()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewStaff($"NV Sửa giờ {Tag()}");
        var workDate = new DateOnly(2026, 11, 2);
        var createdAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

        var seeded = await Factory.WithDbAsync(async db =>
        {
            var shift = Shift.Create(lot.Id, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), createdAt);
            await db.Shifts.AddAsync(shift);

            var assignment = ShiftAssignment.Create(shift, staff, workDate, ShiftTestData.Position(shift, "Trực quầy"), null, manager.UserId, createdAt);
            await db.ShiftAssignments.AddAsync(assignment);
            await db.SaveChangesAsync();
            return assignment;
        });

        // 1) Reason is required (5-500 chars)
        var noReason = await PatchAsync<AttendanceRowDto>(
            AttendanceUrl(lot.Id, $"/{seeded.Id}"),
            new { clockInAt = seeded.StartsAt, clockOutAt = seeded.EndsAt, reason = "   " },
            manager);
        noReason.Status.Should().Be(HttpStatusCode.BadRequest, noReason.Body);
        noReason.Errors!.Should().ContainKey("reason");

        // 2) Outside allowed window -> ATTENDANCE_TIME_INVALID
        var badTime = await PatchAsync<AttendanceRowDto>(
            AttendanceUrl(lot.Id, $"/{seeded.Id}"),
            new { clockInAt = seeded.StartsAt.AddHours(-3), clockOutAt = seeded.EndsAt, reason = "Sửa giờ ngoài khung" },
            manager);
        badTime.Status.Should().Be(HttpStatusCode.BadRequest, badTime.Body);
        badTime.ErrorCode.Should().Be(ShiftMessages.AttendanceTimeInvalidCode);

        // 3) Valid edit creates Attendance row, sets Approved, and writes AttendanceChangeLog (ManagerEdit)
        var edit = await PatchAsync<AttendanceRowDto>(
            AttendanceUrl(lot.Id, $"/{seeded.Id}"),
            new { clockInAt = seeded.StartsAt, clockOutAt = seeded.EndsAt, reason = "Bổ sung chấm công do mất mạng" },
            manager);
        edit.Status.Should().Be(HttpStatusCode.OK, edit.Body);
        edit.Data!.AssignmentId.Should().Be(seeded.Id);
        edit.Data.ReviewStatus.Should().Be("Approved");
        edit.Data.WorkedMinutes.Should().Be(420);
        edit.Data.Phase.Should().Be("Finished");

        var history = await GetAsync<List<AttendanceChangeLogDto>>(
            AttendanceUrl(lot.Id, $"/{seeded.Id}/history"),
            manager);
        history.Status.Should().Be(HttpStatusCode.OK, history.Body);
        history.Data!.Should().ContainSingle();
        history.Data[0].Source.Should().Be("ManagerEdit");
        history.Data[0].Reason.Should().Be("Bổ sung chấm công do mất mạng");
        history.Data[0].OldClockIn.Should().BeNull();
        history.Data[0].NewClockIn.Should().Be(seeded.StartsAt.UtcDateTime);
        history.Data[0].NewClockOut.Should().Be(seeded.EndsAt.UtcDateTime);

        // 4) Lock period and verify edit is rejected with ATTENDANCE_PERIOD_LOCKED
        await Factory.WithDbAsync(async db =>
        {
            var periodLock = AttendancePeriodLock.Create(lot.Id, workDate, workDate, manager.UserId, DateTimeOffset.UtcNow);
            await db.AttendancePeriodLocks.AddAsync(periodLock);
            await db.SaveChangesAsync();
            return true;
        });

        var lockedEdit = await PatchAsync<AttendanceRowDto>(
            AttendanceUrl(lot.Id, $"/{seeded.Id}"),
            new { clockInAt = seeded.StartsAt.AddMinutes(5), clockOutAt = seeded.EndsAt, reason = "Thử sửa khi đã khóa" },
            manager);
        lockedEdit.Status.Should().Be(HttpStatusCode.BadRequest, lockedEdit.Body);
        lockedEdit.ErrorCode.Should().Be(ShiftMessages.AttendancePeriodLockedCode);
    }

    [Fact]
    public async Task ApproveBatch_ApprovesEligibleRows_AndSkipsLockedOrMissingAttendanceRows()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewStaff($"NV Duyệt lô {Tag()}");
        var unlockedDate = new DateOnly(2026, 11, 2);
        var lockedDate = new DateOnly(2026, 11, 3);
        var noAttendanceDate = new DateOnly(2026, 11, 4);
        var createdAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

        var ids = await Factory.WithDbAsync(async db =>
        {
            var shift = Shift.Create(lot.Id, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), createdAt);
            await db.Shifts.AddAsync(shift);

            var aUnlocked = ShiftAssignment.Create(shift, staff, unlockedDate, ShiftTestData.Position(shift, "Trực quầy"), null, manager.UserId, createdAt);
            var aLocked = ShiftAssignment.Create(shift, staff, lockedDate, ShiftTestData.Position(shift, "Trực quầy"), null, manager.UserId, createdAt);
            var aNoAtt = ShiftAssignment.Create(shift, staff, noAttendanceDate, ShiftTestData.Position(shift, "Trực quầy"), null, manager.UserId, createdAt);
            await db.ShiftAssignments.AddRangeAsync(aUnlocked, aLocked, aNoAtt);

            var attUnlocked = Attendance.Create(aUnlocked.Id, lot.Id, staff, aUnlocked.StartsAt);
            attUnlocked.ClockIn(aUnlocked.StartsAt, null, null, null, outsideGeofence: true, FaceCheck.NotChecked, null);

            var attLocked = Attendance.Create(aLocked.Id, lot.Id, staff, aLocked.StartsAt);
            attLocked.ClockIn(aLocked.StartsAt, null, null, null, outsideGeofence: true, FaceCheck.NotChecked, null);

            await db.Attendances.AddRangeAsync(attUnlocked, attLocked);
            await db.AttendancePeriodLocks.AddAsync(
                AttendancePeriodLock.Create(lot.Id, lockedDate, lockedDate, manager.UserId, createdAt));
            await db.SaveChangesAsync();

            return (aUnlocked.Id, aLocked.Id, aNoAtt.Id);
        });

        var result = await PostAsync<ApproveAttendancesResultDto>(
            AttendanceUrl(lot.Id, "/approve"),
            new { assignmentIds = new[] { ids.Item1, ids.Item2, ids.Item3 }, note = "Duyệt hàng loạt" },
            manager);

        result.Status.Should().Be(HttpStatusCode.OK, result.Body);
        result.Data!.Should().Be(new ApproveAttendancesResultDto(Approved: 1, Skipped: 2));

        var statuses = await Factory.WithDbAsync(async db =>
        {
            var u = await db.Attendances.SingleAsync(a => a.ShiftAssignmentId == ids.Item1);
            var l = await db.Attendances.SingleAsync(a => a.ShiftAssignmentId == ids.Item2);
            return (u.ReviewStatus, l.ReviewStatus);
        });

        statuses.Item1.Should().Be(AttendanceReviewStatus.Approved);
        statuses.Item2.Should().Be(AttendanceReviewStatus.PendingReview);
    }

    [Fact]
    public async Task Corrections_ApproveAppliesTimesAndLog_RejectRequiresNote_AndSecondReviewReturnsAlreadyReviewed()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staffName = $"NV Giải trình {Tag()}";
        var staff = NewStaff(staffName);
        var createdAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

        var seeded = await Factory.WithDbAsync(async db =>
        {
            var shift = Shift.Create(lot.Id, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), createdAt);
            await db.Shifts.AddAsync(shift);

            var assign1 = ShiftAssignment.Create(shift, staff, new DateOnly(2026, 11, 2), ShiftTestData.Position(shift, "Trực quầy"), null, manager.UserId, createdAt);
            var assign2 = ShiftAssignment.Create(shift, staff, new DateOnly(2026, 11, 3), ShiftTestData.Position(shift, "Trực quầy"), null, manager.UserId, createdAt);
            await db.ShiftAssignments.AddRangeAsync(assign1, assign2);

            var corr1 = AttendanceCorrection.Create(
                assign1.Id,
                staff,
                lot.Id,
                assign1.StartsAt,
                assign1.EndsAt,
                "Quên bấm ra ca ngày 02/11",
                createdAt);
            var corr2 = AttendanceCorrection.Create(
                assign2.Id,
                staff,
                lot.Id,
                assign2.StartsAt,
                assign2.EndsAt,
                "Điện thoại hết pin ngày 03/11",
                createdAt);
            await db.AttendanceCorrections.AddRangeAsync(corr1, corr2);
            await db.SaveChangesAsync();

            return (assign1, corr1.Id, corr2.Id);
        });

        // 1) List pending corrections
        var list = await GetAsync<PagedResult<CorrectionDto>>(
            AttendanceUrl(lot.Id, "/corrections?status=Pending"),
            manager);
        list.Status.Should().Be(HttpStatusCode.OK, list.Body);
        list.Data!.Items.Should().HaveCount(2);
        list.Data!.Items.Should().AllSatisfy(c => c.StaffName.Should().Be(staffName));

        // 2) Approve first correction -> applies times, writes CorrectionApproved change log, sets Attendance Approved
        var approved = await PostAsync<CorrectionDto>(
            AttendanceUrl(lot.Id, $"/corrections/{seeded.Item2}/approve"),
            new { note = "Đã kiểm tra camera" },
            manager);
        approved.Status.Should().Be(HttpStatusCode.OK, approved.Body);
        approved.Data!.Status.Should().Be("Approved");
        approved.Data.ReviewNote.Should().Be("Đã kiểm tra camera");

        var dbCheck = await Factory.WithDbAsync(async db =>
        {
            var att = await db.Attendances.SingleAsync(a => a.ShiftAssignmentId == seeded.assign1.Id);
            var log = await db.AttendanceChangeLogs.SingleAsync(l => l.ShiftAssignmentId == seeded.assign1.Id);
            return (att, log);
        });
        dbCheck.att.ReviewStatus.Should().Be(AttendanceReviewStatus.Approved);
        dbCheck.att.ClockInAt.Should().Be(seeded.assign1.StartsAt);
        dbCheck.att.ClockOutAt.Should().Be(seeded.assign1.EndsAt);
        dbCheck.log.Source.Should().Be(AttendanceChangeSource.CorrectionApproved);
        dbCheck.log.NewClockIn.Should().Be(seeded.assign1.StartsAt);
        dbCheck.log.NewClockOut.Should().Be(seeded.assign1.EndsAt);

        // 3) Approving or rejecting an already reviewed correction -> CORRECTION_ALREADY_REVIEWED
        var twiceApprove = await PostAsync<CorrectionDto>(
            AttendanceUrl(lot.Id, $"/corrections/{seeded.Item2}/approve"),
            new { note = "Duyệt lại" },
            manager);
        twiceApprove.Status.Should().Be(HttpStatusCode.BadRequest, twiceApprove.Body);
        twiceApprove.ErrorCode.Should().Be(ShiftMessages.CorrectionAlreadyReviewedCode);

        var twiceReject = await PostAsync<CorrectionDto>(
            AttendanceUrl(lot.Id, $"/corrections/{seeded.Item2}/reject"),
            new { note = "Từ chối lại" },
            manager);
        twiceReject.Status.Should().Be(HttpStatusCode.BadRequest, twiceReject.Body);
        twiceReject.ErrorCode.Should().Be(ShiftMessages.CorrectionAlreadyReviewedCode);

        // 4) Reject requires a note
        var rejectNoNote = await PostAsync<CorrectionDto>(
            AttendanceUrl(lot.Id, $"/corrections/{seeded.Item3}/reject"),
            new { note = "   " },
            manager);
        rejectNoNote.Status.Should().Be(HttpStatusCode.BadRequest, rejectNoNote.Body);
        rejectNoNote.Errors!.Should().ContainKey("note");

        var rejected = await PostAsync<CorrectionDto>(
            AttendanceUrl(lot.Id, $"/corrections/{seeded.Item3}/reject"),
            new { note = "Không có trên camera" },
            manager);
        rejected.Status.Should().Be(HttpStatusCode.OK, rejected.Body);
        rejected.Data!.Status.Should().Be("Rejected");
        rejected.Data.ReviewNote.Should().Be("Không có trên camera");

        var rejectAgain = await PostAsync<CorrectionDto>(
            AttendanceUrl(lot.Id, $"/corrections/{seeded.Item3}/reject"),
            new { note = "Từ chối lần 2" },
            manager);
        rejectAgain.Status.Should().Be(HttpStatusCode.BadRequest, rejectAgain.Body);
        rejectAgain.ErrorCode.Should().Be(ShiftMessages.CorrectionAlreadyReviewedCode);
    }

    [Fact]
    public async Task SummaryAndCsv_IncludeOvernightNightMinutes_AndCsvHasBomHeaderAndRowCount()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staffOne = NewStaff($"An Nguyễn {Tag()}");
        var staffTwo = NewStaff($"Bình Trần {Tag()}");
        var createdAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

        var endsAt = await Factory.WithDbAsync(async db =>
        {
            var dayShift = Shift.Create(lot.Id, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), createdAt);
            var nightShift = Shift.Create(lot.Id, "Ca đêm", new TimeOnly(22, 0), new TimeOnly(6, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(22, 0), new TimeOnly(6, 0), 60), createdAt);
            await db.Shifts.AddRangeAsync(dayShift, nightShift);

            // Staff 1: overnight shift 22:00 -> 06:00 VN (420 worked min, 480 night min)
            var aNight = ShiftAssignment.Create(nightShift, staffOne, new DateOnly(2026, 11, 2), ShiftTestData.Position(nightShift, "Tuần tra bãi"), null, manager.UserId, createdAt);
            var attNight = Attendance.Create(aNight.Id, lot.Id, staffOne, aNight.StartsAt);
            attNight.ClockIn(aNight.StartsAt, 10.7m, 106.6m, 10, false, FaceCheck.Matched, 0.99);
            attNight.ClockOut(aNight.EndsAt, 10.7m, 106.6m, 10, false, FaceCheck.Matched, 0.99);

            // Staff 2: daytime shift absent (no attendance row)
            var aAbsent = ShiftAssignment.Create(dayShift, staffTwo, new DateOnly(2026, 11, 2), ShiftTestData.Position(dayShift, "Trực quầy"), null, manager.UserId, createdAt);

            await db.ShiftAssignments.AddRangeAsync(aNight, aAbsent);
            await db.Attendances.AddAsync(attNight);
            await db.SaveChangesAsync();

            return aNight.EndsAt;
        });

        try
        {
            Factory.Clock.Set(endsAt.AddHours(3));

            var summary = await GetAsync<List<StaffAttendanceSummaryDto>>(
                AttendanceUrl(lot.Id, "/summary?from=2026-11-02&to=2026-11-03"),
                manager);
            summary.Status.Should().Be(HttpStatusCode.OK, summary.Body);
            summary.Data!.Should().HaveCount(2);

            var s1 = summary.Data.Single(x => x.StaffUserId == staffOne);
            s1.Shifts.Should().Be(1);
            s1.WorkedMinutes.Should().Be(420);
            s1.NightMinutes.Should().Be(480);

            var s2 = summary.Data.Single(x => x.StaffUserId == staffTwo);
            s2.Shifts.Should().Be(1);
            s2.AbsentCount.Should().Be(1);

            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                AttendanceUrl(lot.Id, "/summary.csv?from=2026-11-02&to=2026-11-03"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", manager.Token);

            var response = await Client.SendAsync(request);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");

            var bytes = await response.Content.ReadAsByteArrayAsync();
            bytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);

            var csv = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            var lines = csv.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
            lines.Should().HaveCount(3);
            lines[0].Should().Be("Mã nhân viên,Họ tên,Số ca,Giờ làm,Giờ đêm,Đi trễ,Về sớm,Vắng,Thiếu giờ ra,Chờ duyệt");
            lines[1].Should().Contain("\"7.00\",\"8.00\"");
        }
        finally
        {
            Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Locks_RejectPendingReview_RejectOverlap_AndCreateLockWhenClean()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager);
        var staff = NewStaff($"NV Chốt công {Tag()}");
        var workDate = new DateOnly(2026, 11, 2);
        var createdAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

        var assignmentId = await Factory.WithDbAsync(async db =>
        {
            var shift = Shift.Create(lot.Id, "Ca ngày", new TimeOnly(8, 0), new TimeOnly(16, 0), 60, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 60), createdAt);
            await db.Shifts.AddAsync(shift);

            var assignment = ShiftAssignment.Create(shift, staff, workDate, ShiftTestData.Position(shift, "Trực quầy"), null, manager.UserId, createdAt);
            await db.ShiftAssignments.AddAsync(assignment);

            var att = Attendance.Create(assignment.Id, lot.Id, staff, assignment.StartsAt);
            att.ClockIn(assignment.StartsAt, null, null, null, outsideGeofence: true, FaceCheck.NotChecked, null);
            await db.Attendances.AddAsync(att);
            await db.SaveChangesAsync();

            return assignment.Id;
        });

        // 1) Cannot lock while an attendance row is PendingReview -> ATTENDANCE_PENDING_REVIEW
        var pendingLock = await PostAsync<AttendancePeriodLockDto>(
            AttendanceUrl(lot.Id, "/locks"),
            new { from = "2026-11-01", to = "2026-11-05" },
            manager);
        pendingLock.Status.Should().Be(HttpStatusCode.BadRequest, pendingLock.Body);
        pendingLock.ErrorCode.Should().Be(ShiftMessages.AttendancePendingReviewCode);

        // 2) Approve the pending row, then lock succeeds (201 Created)
        (await PostAsync<ApproveAttendancesResultDto>(
            AttendanceUrl(lot.Id, "/approve"),
            new { assignmentIds = new[] { assignmentId } },
            manager)).Status.Should().Be(HttpStatusCode.OK);

        var createdLock = await PostAsync<AttendancePeriodLockDto>(
            AttendanceUrl(lot.Id, "/locks"),
            new { from = "2026-11-01", to = "2026-11-05" },
            manager);
        createdLock.Status.Should().Be(HttpStatusCode.Created, createdLock.Body);
        createdLock.Data!.From.Should().Be("2026-11-01");
        createdLock.Data.To.Should().Be("2026-11-05");

        // 3) Overlapping lock -> ATTENDANCE_PERIOD_LOCKED
        var overlapLock = await PostAsync<AttendancePeriodLockDto>(
            AttendanceUrl(lot.Id, "/locks"),
            new { from = "2026-11-04", to = "2026-11-10" },
            manager);
        overlapLock.Status.Should().Be(HttpStatusCode.BadRequest, overlapLock.Body);
        overlapLock.ErrorCode.Should().Be(ShiftMessages.AttendancePeriodLockedCode);

        var locks = await GetAsync<List<AttendancePeriodLockDto>>(AttendanceUrl(lot.Id, "/locks"), manager);
        locks.Status.Should().Be(HttpStatusCode.OK, locks.Body);
        locks.Data!.Should().ContainSingle(l => l.Id == createdLock.Data.Id);
    }

    [Fact]
    public async Task AnotherManagersLot_Returns404()
    {
        var owner = NewManager();
        var intruder = NewManager();
        var lot = await CreateOkAsync(owner);

        (await GetAsync<object>(AttendanceUrl(lot.Id, "?from=2026-11-01&to=2026-11-07"), intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await PatchAsync<object>(AttendanceUrl(lot.Id, $"/{Guid.NewGuid()}"), new { reason = "Lý do hợp lệ" }, intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>(AttendanceUrl(lot.Id, $"/{Guid.NewGuid()}/history"), intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync<object>(AttendanceUrl(lot.Id, "/approve"), new { assignmentIds = new[] { Guid.NewGuid() } }, intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>(AttendanceUrl(lot.Id, "/corrections"), intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync<object>(AttendanceUrl(lot.Id, $"/corrections/{Guid.NewGuid()}/approve"), new { }, intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync<object>(AttendanceUrl(lot.Id, $"/corrections/{Guid.NewGuid()}/reject"), new { note = "Không" }, intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>(AttendanceUrl(lot.Id, "/summary?from=2026-11-01&to=2026-11-07"), intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>(AttendanceUrl(lot.Id, "/summary.csv?from=2026-11-01&to=2026-11-07"), intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync<object>(AttendanceUrl(lot.Id, "/locks"), new { from = "2026-11-01", to = "2026-11-05" }, intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
        (await GetAsync<object>(AttendanceUrl(lot.Id, "/locks"), intruder))
            .Status.Should().Be(HttpStatusCode.NotFound);
    }
}
