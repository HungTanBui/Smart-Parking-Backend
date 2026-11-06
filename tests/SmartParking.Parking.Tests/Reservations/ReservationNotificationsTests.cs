using SmartParking.Parking.Application.Features.Reservations;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Highlight markers in reservation notifications come only from the template; slot codes typed by managers cannot add any.
/// </summary>
public class ReservationNotificationsTests
{
    [Theory]
    [InlineData("A-01", "**A-01**")]
    [InlineData("A**01", "**A01**")]
    [InlineData("**x** y *", "**x y **")]
    public void Bold_ShouldWrapTheValue_AndDropStarsFromIt(string value, string expected)
    {
        ReservationNotifications.Bold(value).Should().Be(expected);
    }
}
