using SmartParking.Booking.Tests.Application;
// Bug: B-05
// Expected: an hourly reservation has a maximum duration and a maximum advance-booking window.
// Fix at:  src/Services/Booking/SmartParking.Booking.Application/Features/Reservations/Commands/CreatePendingReservation/CreatePendingReservationCommandValidator.cs
//          (~line 29-34: StartTime has only a "not in the past" rule, EndTime only "after start")
// Owner:   Trần Đình Quốc Hưng
// ASSUMPTION (owner decides the real numbers): max duration 24 hours, max advance 30 days. The inputs below are far past any
//          sensible limit (90 days long, 2 years ahead) so the test stays valid for any limit the owner picks.
using FluentAssertions;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

public class B05_DurationAndAdvanceLimitTests
{
    private static CreatePendingReservationCommand Command(DateTime start, DateTime end) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "51A-12345", "car4", start, end);

    [Fact]
    public async Task Validate_WhenHourlyDurationIs90Days_ShouldFail()
    {
        // Arrange
        var start = DateTime.UtcNow.AddHours(1);

        // Act
        var result = await new CreatePendingReservationCommandValidator(new OwnsEveryPlate()).ValidateAsync(Command(start, start.AddDays(90)));

        // Assert
        result.IsValid.Should().BeFalse("B-05: a 90-day hourly reservation passes validation (no maximum duration)");
    }

    [Fact]
    public async Task Validate_WhenStartIsTwoYearsAhead_ShouldFail()
    {
        // Arrange
        var start = DateTime.UtcNow.AddYears(2);

        // Act
        var result = await new CreatePendingReservationCommandValidator(new OwnsEveryPlate()).ValidateAsync(Command(start, start.AddHours(2)));

        // Assert
        result.IsValid.Should().BeFalse("B-05: a reservation starting 2 years ahead passes validation (no maximum advance window)");
    }
}
