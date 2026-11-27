using FluentAssertions;
using SmartParking.Booking.Application.Common.Time;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for <see cref="ReservationTime.ToUtc"/>.
/// </summary>
public class ReservationTimeTests
{
    /// <summary>
    /// Verifies UTC conversion for UTC, Local, and Unspecified <see cref="DateTimeKind"/> values.
    /// </summary>
    [Fact]
    public void ReservationTime_ToUtc_HandlesAllDateTimeKinds()
    {
        var utc = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var local = utc.ToLocalTime();
        var unspecified = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Unspecified);

        ReservationTime.ToUtc(utc).Should().Be(utc);
        ReservationTime.ToUtc(local).Should().Be(local.ToUniversalTime());
        var convertedUnspecified = ReservationTime.ToUtc(unspecified);
        convertedUnspecified.Kind.Should().Be(DateTimeKind.Utc);
        convertedUnspecified.Should().Be(utc);
    }
}
