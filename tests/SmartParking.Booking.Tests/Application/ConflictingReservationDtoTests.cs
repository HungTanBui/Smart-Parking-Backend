using FluentAssertions;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Tests.BugRepro;

namespace SmartParking.Booking.Tests.Application;

public class ConflictingReservationDtoTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    [Fact]
    public void From_WhenOldBookingIsUnpaid_ShouldBeCancellableWithoutMoney()
    {
        var dto = ConflictingReservationDto.From(ReservationFactory.Pending(Guid.NewGuid(), Now.AddMinutes(5), Now.AddHours(1)), Now);

        dto.CanCancel.Should().BeTrue();
        dto.RefundPercent.Should().Be(0);
        dto.Status.Should().Be("Pending");
    }

    [Theory]
    [InlineData(180, true, 100)]
    [InlineData(30, true, 0)]
    [InlineData(10, false, 0)]
    public void From_WhenOldBookingIsPaid_ShouldFollowTheCancelRule(int startsInMinutes, bool canCancel, int percent)
    {
        var start = Now.AddMinutes(startsInMinutes);
        var dto = ConflictingReservationDto.From(ReservationFactory.Confirmed(Guid.NewGuid(), start, start.AddHours(1)), Now);

        dto.CanCancel.Should().Be(canCancel);
        dto.RefundPercent.Should().Be(percent);
        dto.CancelNote.Should().NotBeNullOrWhiteSpace();
    }
}
