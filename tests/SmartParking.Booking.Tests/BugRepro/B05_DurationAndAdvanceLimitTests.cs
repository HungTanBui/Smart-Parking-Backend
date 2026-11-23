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
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;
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

    [Theory]
    [InlineData(51 * 60, true)]           // the 51-hour booking the Owner was refused on 23/11
    [InlineData(7 * 24 * 60, true)]       // exactly one week
    [InlineData(7 * 24 * 60 + 1, false)]  // one minute past a week
    public async Task Validate_HourlyDuration_ShouldAllowUpToOneWeek(int minutes, bool expectedValid)
    {
        // Arrange
        var start = DateTime.UtcNow.AddHours(1);

        // Act
        var result = await new CreatePendingReservationCommandValidator(new OwnsEveryPlate()).ValidateAsync(Command(start, start.AddMinutes(minutes)));

        // Assert
        result.IsValid.Should().Be(expectedValid);
    }

    [Theory]
    [InlineData(7 * 24 * 60, "Hourly", true)]
    [InlineData(7 * 24 * 60 + 1, "Hourly", false)]  // QA-02: the quote used to price stays the booking refuses
    [InlineData(60 * 24 * 60, "Monthly", true)]     // monthly ignores the requested end time
    public void Quote_Duration_ShouldMatchTheBookingLimit(int minutes, string bookingType, bool expectedValid)
    {
        // Arrange
        var start = DateTime.UtcNow.AddHours(1);

        // Act
        var result = new GetReservationQuoteQueryValidator().Validate(
            new GetReservationQuoteQuery(Guid.NewGuid(), start, start.AddMinutes(minutes), bookingType));

        // Assert
        result.IsValid.Should().Be(expectedValid);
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
