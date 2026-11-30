using FluentAssertions;
using Moq;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using Xunit;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>Row 18: staff act at a lot only inside their shift when the lot has a roster today.</summary>
public class IsStaffOnShiftHandlerTests
{
    private static readonly Guid Lot = Guid.NewGuid();
    private static readonly Guid Staff = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 11, 20);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static ShiftAssignment MorningShift(Guid staff)
    {
        var created = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var shift = Shift.Create(Lot, "Ca sáng", new TimeOnly(8, 0), new TimeOnly(16, 0), 0, null, created);
        return ShiftAssignment.Create(shift, staff, Day, ShiftTestData.Position(shift), null, Guid.NewGuid(), created);
    }

    private static Task<bool> Ask(IReadOnlyList<ShiftAssignment> roster, DateTimeOffset nowLocal)
    {
        var repo = new Mock<IShiftAssignmentRepository>();
        repo.Setup(r => r.GetByLotAndDateRangeAsync(Lot, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(roster);
        repo.Setup(r => r.GetByStaffAndTimeRangeAsync(Staff, It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(roster.Where(a => a.StaffUserId == Staff).ToList());
        return new IsStaffOnShiftHandler(repo.Object, new FixedTime(nowLocal)).Handle(new IsStaffOnShiftQuery(Staff, Lot), CancellationToken.None);
    }

    [Fact]
    public async Task Handle_WhenLotHasNoRosterToday_AllowsAssignedStaff()
    {
        (await Ask(Array.Empty<ShiftAssignment>(), new DateTimeOffset(2026, 11, 20, 22, 0, 0, TimeSpan.FromHours(7)))).Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WhenInsideOwnShift_Allows()
    {
        (await Ask(new[] { MorningShift(Staff) }, new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(7)))).Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WhenRosterExistsButStaffIsOffShift_Refuses()
    {
        var roster = new[] { MorningShift(Staff), MorningShift(Guid.NewGuid()) };
        (await Ask(roster, new DateTimeOffset(2026, 11, 20, 20, 0, 0, TimeSpan.FromHours(7)))).Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WithinGraceBeforeShift_Allows()
    {
        (await Ask(new[] { MorningShift(Staff) }, new DateTimeOffset(2026, 11, 20, 7, 40, 0, TimeSpan.FromHours(7)))).Should().BeTrue();
    }

    /// <summary>Verifies <see cref="IsStaffOnShiftHandler"/> defaults to <see cref="TimeProvider.System"/> when <c>time</c> is null.</summary>
    [Fact]
    public async Task Handle_WithDefaultSystemClock_AllowsWhenLotHasNoRoster()
    {
        var repo = new Mock<IShiftAssignmentRepository>();
        repo.Setup(r => r.GetByLotAndDateRangeAsync(Lot, It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ShiftAssignment>());

        var handler = new IsStaffOnShiftHandler(repo.Object);
        (await handler.Handle(new IsStaffOnShiftQuery(Staff, Lot), CancellationToken.None)).Should().BeTrue();
    }
}
