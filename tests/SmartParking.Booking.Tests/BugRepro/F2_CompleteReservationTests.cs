// Bug: F2 (Booking side)
// Expected: the flow that consumes a prepaid booking at check-out marks the reservation Completed, so a second
//           check-out cannot consume the same prepaid amount again (and a non-Confirmed reservation cannot be completed).
// Fix at:  src/Services/Booking/SmartParking.Booking.Domain/Entities/Reservation.cs:231 (MarkAsCompleted has no guard and
//          nothing calls it) plus a new Booking entry point that Session calls (Session today only calls the read-only
//          CheckActiveBookingForCheckIn rpc: Session.Infrastructure/GrpcClients/PrepaidBookingGrpcLookup.cs).
// Owner:   Trần Đình Quốc Hưng (Reservation.cs)
// Assumption: the entry point is a MediatR request or BookingGrpc rpc whose name contains Complete/Consume/Redeem.
using System.Reflection;
using FluentAssertions;
using MediatR;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Shared.Grpc.Booking;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "F2")]
public class F2_CompleteReservationTests
{
    [Theory]
    [InlineData(ReservationStatus.Pending)]
    [InlineData(ReservationStatus.Cancelled)]
    [InlineData(ReservationStatus.Expired)]
    [InlineData(ReservationStatus.Completed)]
    public void MarkAsCompleted_WhenNotConfirmed_ShouldThrow(ReservationStatus from)
    {
        // Arrange: reach each status through the public transitions
        var r = ReservationFactory.Pending(Guid.NewGuid(), DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3));
        switch (from)
        {
            case ReservationStatus.Cancelled: r.MarkAsCancelled(); break;
            case ReservationStatus.Expired: r.MarkAsExpired(); break;
            case ReservationStatus.Completed: r.MarkAsConfirmed(); r.MarkAsCompleted(); break;
        }

        // Act
        var act = () => r.MarkAsCompleted();

        // Assert
        act.Should().Throw<InvalidOperationException>(
            "F2: only a Confirmed reservation can be completed; completing from {0} must be refused so a prepaid booking cannot be consumed twice", from);
    }

    [Fact]
    public void BookingService_WhenSessionChecksOut_ShouldExposeAnEntryPointThatCompletesTheReservation()
    {
        // Arrange
        var rpcNames = typeof(BookingGrpc.BookingGrpcBase)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(m => m.Name);
        var requestNames = typeof(ReservationDto).Assembly.GetTypes()
            .Where(t => typeof(IBaseRequest).IsAssignableFrom(t))
            .Select(t => t.Name);

        // Act
        var candidates = rpcNames.Concat(requestNames)
            .Where(n => n.Contains("Complete", StringComparison.OrdinalIgnoreCase) ||
                        n.Contains("Consume", StringComparison.OrdinalIgnoreCase) ||
                        n.Contains("Redeem", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Assert
        candidates.Should().NotBeEmpty(
            "F2: Booking has no rpc/command that completes a reservation when its prepaid amount is consumed at check-out; " +
            "Reservation.MarkAsCompleted() is never called, so the same reservation can be consumed by every later check-out");
    }
}
