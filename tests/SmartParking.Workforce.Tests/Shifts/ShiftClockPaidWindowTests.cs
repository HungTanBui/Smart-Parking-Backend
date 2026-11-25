using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>Worked and night minutes only count inside the scheduled shift hours.</summary>
public class ShiftClockPaidWindowTests
{
    private static readonly DateOnly WorkDate = new(2026, 11, 2);
    private static readonly DateTimeOffset CreatedAt = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);

    private static ShiftAssignment Assign(TimeOnly start, TimeOnly end, int breakMinutes, TimeOnly? breakStart)
    {
        var shift = Shift.Create(Guid.NewGuid(), "Ca", start, end, breakMinutes, breakStart, CreatedAt);
        return ShiftAssignment.Create(shift, Guid.NewGuid(), WorkDate, ShiftTestData.Position(shift), null, Guid.NewGuid(), CreatedAt);
    }

    private static DateTimeOffset Vn(int day, int hour, int minute) =>
        new(2026, 11, day, hour, minute, 0, ShiftClock.VietnamOffset);

    [Fact]
    public void ClockInBeforeShiftStart_IsNotCountedAsWorkedOrNight()
    {
        // Ca sáng 06:00–14:00, nghỉ 09:45–10:15; vào 05:52, ra 14:00
        var a = Assign(new TimeOnly(6, 0), new TimeOnly(14, 0), 30, new TimeOnly(9, 45));

        ShiftClock.PaidWorkedMinutes(a, Vn(2, 5, 52), Vn(2, 14, 0)).Should().Be(450);
        ShiftClock.PaidNightMinutes(a, Vn(2, 5, 52), Vn(2, 14, 0)).Should().Be(0);
    }

    [Fact]
    public void ClockOutAfterShiftEnd_IsCutAtShiftEnd()
    {
        var a = Assign(new TimeOnly(6, 0), new TimeOnly(14, 0), 30, new TimeOnly(9, 45));

        ShiftClock.PaidWorkedMinutes(a, Vn(2, 6, 0), Vn(2, 14, 40)).Should().Be(450);
    }

    [Fact]
    public void LateAndEarly_CountOnlyTimeActuallyWorked()
    {
        // vào 06:30, ra 13:45 = 435 phút trong ca, trừ 30 phút nghỉ
        var a = Assign(new TimeOnly(6, 0), new TimeOnly(14, 0), 30, new TimeOnly(9, 45));

        ShiftClock.PaidWorkedMinutes(a, Vn(2, 6, 30), Vn(2, 13, 45)).Should().Be(405);
    }

    [Fact]
    public void LeavingBeforeTheBreak_DoesNotSubtractTheBreak()
    {
        var a = Assign(new TimeOnly(6, 0), new TimeOnly(14, 0), 30, new TimeOnly(9, 45));

        ShiftClock.PaidWorkedMinutes(a, Vn(2, 6, 0), Vn(2, 9, 0)).Should().Be(180);
    }

    [Fact]
    public void OvernightShift_NightMinutesStayInsideTheShift()
    {
        // Ca tối 19:00–02:00, vào 18:40, ra 02:30: đêm chỉ tính 22:00–02:00
        var a = Assign(new TimeOnly(19, 0), new TimeOnly(2, 0), 30, new TimeOnly(22, 15));

        ShiftClock.PaidNightMinutes(a, Vn(2, 18, 40), Vn(3, 2, 30)).Should().Be(240);
        ShiftClock.PaidWorkedMinutes(a, Vn(2, 18, 40), Vn(3, 2, 30)).Should().Be(390);
    }

    [Fact]
    public void ClockOutBeforeShiftStart_GivesZero()
    {
        var a = Assign(new TimeOnly(6, 0), new TimeOnly(14, 0), 30, new TimeOnly(9, 45));

        ShiftClock.PaidWorkedMinutes(a, Vn(2, 5, 0), Vn(2, 5, 50)).Should().Be(0);
        ShiftClock.PaidNightMinutes(a, Vn(2, 5, 0), Vn(2, 5, 50)).Should().Be(0);
    }
}
