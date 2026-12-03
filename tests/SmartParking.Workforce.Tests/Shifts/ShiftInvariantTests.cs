using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Tests.Shifts;

/// <summary>
/// The rules a shift and a duty position check on their own, before anything is saved.
/// </summary>
public class ShiftInvariantTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 1, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// A shift needs a lot and a name of 1–50 characters, on create and on update.
    /// </summary>
    [Fact]
    public void Shift_NeedsALotAndAShortName()
    {
        var noLot = () => Shift.Create(Guid.Empty, "Ca sáng", new TimeOnly(6, 0), new TimeOnly(14, 0), 0, null, Now);
        noLot.Should().Throw<ArgumentException>().WithParameterName("parkingLotId");

        foreach (var name in new[] { "", "   ", new string('x', 51) })
        {
            var badName = () => Shift.Create(Guid.NewGuid(), name, new TimeOnly(6, 0), new TimeOnly(14, 0), 0, null, Now);
            badName.Should().Throw<ArgumentException>().WithParameterName("name");
        }

        var shift = Shift.Create(Guid.NewGuid(), "Ca sáng", new TimeOnly(6, 0), new TimeOnly(14, 0), 30, null, Now);
        var rename = () => shift.Update(" ", new TimeOnly(6, 0), new TimeOnly(14, 0), 30, null);
        rename.Should().Throw<ArgumentException>().WithParameterName("name");
        shift.Name.Should().Be("Ca sáng");
    }

    /// <summary>
    /// A shift with a break and no break start gets one in the middle of the shift, rounded down to 15 minutes.
    /// </summary>
    [Fact]
    public void Shift_WithABreakAndNoStart_GetsTheMiddleOfTheShift()
    {
        var shift = Shift.Create(Guid.NewGuid(), "Ca chiều", new TimeOnly(14, 0), new TimeOnly(22, 0), 30, null, Now);

        shift.BreakStartTime.Should().Be(new TimeOnly(17, 45));
    }

    /// <summary>
    /// A duty position belongs to a lot.
    /// </summary>
    [Fact]
    public void Position_NeedsALot()
    {
        var create = () => LotPosition.Create(Guid.Empty, "Cổng vào", 10, Now);

        create.Should().Throw<ArgumentException>().WithParameterName("parkingLotId");
    }
}
