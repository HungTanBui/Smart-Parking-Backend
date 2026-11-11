using FluentAssertions;
using SmartParking.Booking.Application.Features.Reservations;
using SmartParking.Booking.Domain.Entities;
using Xunit;

namespace SmartParking.Booking.Tests.Application;

public class ReservationNotificationsTests
{
    private static Reservation MakeReservation() =>
        Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-12",
            Guid.NewGuid(), "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3),
            totalAmount: 50_000, holdDurationMinutes: 15,
            parkingLotName: "Bãi Bitexco");

    [Fact]
    public void Created_ShouldBuildMessageWithPayLink()
    {
        var res = MakeReservation();
        var msg = ReservationNotifications.Created(res);

        msg.Category.Should().Be("Booking");
        msg.UserId.Should().Be(res.UserId);
        msg.LinkUrl.Should().Be("/booking?tab=history");
        msg.SendEmail.Should().BeFalse();
        msg.Body.Should().Contain(res.ReservationCode);
    }

    [Fact]
    public void Confirmed_ShouldBuildMessageWithEmail()
    {
        var res = MakeReservation();
        res.MarkAsConfirmed();
        var msg = ReservationNotifications.Confirmed(res);

        msg.SendEmail.Should().BeTrue();
        msg.LinkUrl.Should().Be("/history");
        msg.Body.Should().Contain(res.ReservationCode);
    }

    [Fact]
    public void Cancelled_ShouldBuildMessageWithoutLink()
    {
        var res = MakeReservation();
        res.MarkAsCancelled();
        var msg = ReservationNotifications.Cancelled(res);

        msg.LinkUrl.Should().BeNull();
        msg.SendEmail.Should().BeFalse();
    }
}
