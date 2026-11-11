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

    [Fact]
    public void Confirmed_ShouldFormatMoneyInVietnamese_WhateverTheHostCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        try
        {
            var start = new DateTime(2026, 11, 6, 1, 0, 0, DateTimeKind.Utc);
            var reservation = SmartParking.Parking.Domain.Entities.Reservation.CreatePending(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(),
                "51A-123.45", "Car", start, start.AddHours(2), 1_234_000);

            var body = ReservationNotifications.Confirmed(reservation).Body;

            body.Should().Contain("**1.234.000 đ**").And.Contain("**08:00 06/11**");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Created_ShouldNotSendEmail_WhenReservationIsPending()
    {
        var start = DateTime.UtcNow;
        var reservation = SmartParking.Parking.Domain.Entities.Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(),
            "51A-123.45", "Car", start, start.AddHours(2), 1_234_000);

        var notification = ReservationNotifications.Created(reservation);
        notification.SendEmail.Should().BeFalse();
    }

    [Fact]
    public void Cancelled_ShouldNotSendEmail()
    {
        var start = DateTime.UtcNow;
        var reservation = SmartParking.Parking.Domain.Entities.Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(),
            "51A-123.45", "Car", start, start.AddHours(2), 1_234_000);

        var notification = ReservationNotifications.Cancelled(reservation);
        notification.SendEmail.Should().BeFalse();
    }

    [Fact]
    public void Expired_ShouldNotSendEmail()
    {
        var start = DateTime.UtcNow;
        var reservation = SmartParking.Parking.Domain.Entities.Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(),
            "51A-123.45", "Car", start, start.AddHours(2), 1_234_000);

        var notification = ReservationNotifications.Expired(reservation);
        notification.SendEmail.Should().BeFalse();
    }
}
