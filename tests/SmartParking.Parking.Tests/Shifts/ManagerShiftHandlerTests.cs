using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Shifts;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Shifts;

public sealed class ManagerShiftHandlerTests
{
    /// <summary>Checks that a missing shift name is rejected by the create validator.</summary>
    [Fact]
    public void CreateShiftValidator_MissingName_IsInvalid()
    {
        var validator = new CreateShiftCommandValidator();

        var result = validator.Validate(new CreateShiftCommand(
            Guid.NewGuid(), string.Empty, "08:00", "16:00", 30));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(x => x.PropertyName == nameof(CreateShiftCommand.Name));
    }

    /// <summary>Checks the assignment date-count and position validation rules.</summary>
    [Fact]
    public void AssignShiftsValidator_InvalidDateCountAndPosition_IsInvalid()
    {
        var validator = new AssignShiftsCommandValidator();
        var dates = Enumerable.Range(0, 32).Select(x => new DateOnly(2026, 11, 1).AddDays(x)).ToList();

        var result = validator.Validate(new AssignShiftsCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            dates,
            Guid.Empty,
            null,
            Guid.NewGuid()));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(x => x.PropertyName == nameof(AssignShiftsCommand.Dates));
        result.Errors.Should().Contain(x => x.PropertyName == nameof(AssignShiftsCommand.PositionId));
    }

    /// <summary>Checks that invalid duration uses the stable shift-time business error.</summary>
    [Fact]
    public async Task CreateShiftHandler_InvalidDuration_UsesStableBusinessError()
    {
        var shifts = new Mock<IShiftRepository>();
        shifts.Setup(x => x.ActiveNameExistsAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var unitOfWork = new Mock<IUnitOfWork>();
        var handler = new CreateShiftHandler(shifts.Object, unitOfWork.Object, new FakeTimeProvider());

        var act = () => handler.Handle(new CreateShiftCommand(
            Guid.NewGuid(), "Short", "08:00", "08:30", 0), CancellationToken.None);

        var exception = await act.Should().ThrowAsync<BusinessRuleException>();
        exception.Which.ErrorCode.Should().Be(ShiftMessages.ShiftTimeInvalidCode);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Checks that a later overlap prevents the complete batch from being staged or saved.</summary>
    [Fact]
    public async Task AssignShiftsHandler_WhenSecondDateOverlaps_DoesNotStageOrSaveBatch()
    {
        var now = new DateTimeOffset(2026, 11, 4, 1, 0, 0, TimeSpan.Zero);
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var shift = Shift.Create(
            lotId, "Day", new TimeOnly(8, 0), new TimeOnly(16, 0), 30, ShiftTestData.MiddleBreak(new TimeOnly(8, 0), new TimeOnly(16, 0), 30), now);
        var blockerShift = Shift.Create(
            Guid.NewGuid(), "Blocker", new TimeOnly(10, 0), new TimeOnly(12, 0), 0, ShiftTestData.MiddleBreak(new TimeOnly(10, 0), new TimeOnly(12, 0), 0), now);
        var blocker = ShiftAssignment.Create(
            blockerShift,
            staffId,
            new DateOnly(2026, 11, 11),
            ShiftTestData.Position(blockerShift, "Cổng vào"),
            null,
            managerId,
            now);

        var shifts = new Mock<IShiftRepository>();
        shifts.Setup(x => x.GetByIdAsync(shift.Id, It.IsAny<CancellationToken>())).ReturnsAsync(shift);
        var assignments = new Mock<IShiftAssignmentRepository>();
        assignments.SetupSequence(x => x.GetByStaffAndTimeRangeAsync(
                staffId,
                It.IsAny<DateTimeOffset>(),
                It.IsAny<DateTimeOffset>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([])
            .ReturnsAsync([blocker]);
        var staffAssignments = new Mock<IStaffAssignmentRepository>();
        staffAssignments.Setup(x => x.GetActiveAssignmentsByLotIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([StaffAssignment.Create(staffId, lotId, managerId)]);
        var unitOfWork = new Mock<IUnitOfWork>();
        var clock = new FakeTimeProvider();
        clock.Set(now);
        var position = ShiftTestData.Position(shift, "Cổng vào");
        var positions = new Mock<ILotPositionRepository>();
        positions.Setup(x => x.GetByIdAsync(position.Id, It.IsAny<CancellationToken>())).ReturnsAsync(position);
        var handler = new AssignShiftsHandler(
            shifts.Object,
            positions.Object,
            assignments.Object,
            staffAssignments.Object,
            unitOfWork.Object,
            clock);

        var act = () => handler.Handle(new AssignShiftsCommand(
            lotId,
            shift.Id,
            staffId,
            [new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 11)],
            position.Id,
            null,
            managerId), CancellationToken.None);

        var exception = await act.Should().ThrowAsync<ConflictException>();
        exception.Which.ErrorCode.Should().Be(ShiftMessages.ShiftOverlapCode);
        assignments.Verify(x => x.AddRangeAsync(
            It.IsAny<IReadOnlyCollection<ShiftAssignment>>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Checks the default Vietnam Monday-through-Sunday schedule range.</summary>
    [Fact]
    public void GetLotScheduleHandler_DefaultRange_IsCurrentVietnamWeek()
    {
        var today = new DateOnly(2026, 11, 4);

        var range = GetLotScheduleHandler.ResolveRange(null, null, today);

        range.From.Should().Be(new DateOnly(2026, 11, 2));
        range.To.Should().Be(new DateOnly(2026, 11, 8));
    }
}
