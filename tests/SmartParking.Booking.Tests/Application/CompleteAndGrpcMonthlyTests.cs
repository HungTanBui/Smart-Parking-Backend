using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Features.Reservations.Commands.CompleteReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Unit tests verifying monthly subscription lookup over Booking gRPC and safe no-op completion semantics.
/// </summary>
public class CompleteAndGrpcMonthlyTests
{
    /// <summary>
    /// Verifies that <see cref="GetBookingForGrpcHandler"/> returns monthly subscription metadata
    /// with <c>BookingType = "Monthly"</c> when Session looks up a linked monthly pass by ID.
    /// </summary>
    [Fact]
    public async Task GetBookingForGrpc_ResolvesReservationBookingType_AndMonthlySubscriptionContract()
    {
        var resRepo = new Mock<IReservationRepository>();
        var subRepo = new Mock<IMonthlySubscriptionRepository>();

        var hourlyRes = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A01",
            Guid.NewGuid(), "51A-111.11", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 60_000);
        hourlyRes.MarkAsConfirmed();
        resRepo.Setup(r => r.GetByIdAsync(hourlyRes.Id, It.IsAny<CancellationToken>())).ReturnsAsync(hourlyRes);

        var (subscription, _) = MonthlySubscription.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), "Lot A", SubscriptionPlanType.Fixed,
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B05",
            "51A-222.22", "car4", DateTime.UtcNow.AddDays(-5), 1, 1_500_000);
        subRepo.Setup(s => s.GetByIdAsync(subscription.Id, It.IsAny<CancellationToken>())).ReturnsAsync(subscription);

        var handler = new GetBookingForGrpcHandler(resRepo.Object, subRepo.Object);

        var hourlyDto = await handler.Handle(new GetBookingForGrpcQuery(hourlyRes.Id), CancellationToken.None);
        var subDto = await handler.Handle(new GetBookingForGrpcQuery(subscription.Id), CancellationToken.None);

        hourlyDto.Should().NotBeNull();
        hourlyDto!.BookingType.Should().Be("Hourly");

        subDto.Should().NotBeNull();
        subDto!.OrderKind.Should().Be("MonthlySubscription");
        subDto.BookingType.Should().Be("Monthly");
        subDto.PlateNumber.Should().Be("51A-222.22");
        subDto.TotalAmount.Should().Be(1_500_000);
    }

    /// <summary>
    /// Verifies that <see cref="CompleteReservationCommandHandler"/> returns <c>true</c> cleanly
    /// without mutating a monthly pass or monthly subscription contract or releasing its slot hold.
    /// </summary>
    [Fact]
    public async Task CompleteReservation_WhenMonthlyPassOrSubscription_PreservesWithoutReleasingSlot()
    {
        var resRepo = new Mock<IReservationRepository>();
        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        var parkingGateway = new Mock<IParkingSlotGateway>();
        var uow = new Mock<IUnitOfWork>();

        var monthlyRes = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "M01",
            Guid.NewGuid(), "51A-333.33", "car4",
            DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(29), 1_600_000,
            bookingType: BookingType.Monthly);
        monthlyRes.MarkAsConfirmed();
        resRepo.Setup(r => r.GetByIdAsync(monthlyRes.Id, It.IsAny<CancellationToken>())).ReturnsAsync(monthlyRes);

        var (subscription, _) = MonthlySubscription.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), "Lot A", SubscriptionPlanType.Random,
            null, null, null, null,
            "51A-444.44", "car4", DateTime.UtcNow.AddDays(-1), 1, 1_500_000);
        subRepo.Setup(s => s.GetByIdAsync(subscription.Id, It.IsAny<CancellationToken>())).ReturnsAsync(subscription);

        var handler = new CompleteReservationCommandHandler(
            resRepo.Object, parkingGateway.Object, uow.Object, subRepo.Object);

        (await handler.Handle(new CompleteReservationCommand(monthlyRes.Id), CancellationToken.None)).Should().BeTrue();
        (await handler.Handle(new CompleteReservationCommand(subscription.Id), CancellationToken.None)).Should().BeTrue();

        monthlyRes.Status.Should().Be(ReservationStatus.Confirmed);
        parkingGateway.Verify(p => p.ReleaseSlotHoldAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
