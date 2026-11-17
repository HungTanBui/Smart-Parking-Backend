// Bug: B-01
// Expected: a booking that starts later than the 15-minute pending window must NOT put a physical hold on the slot now
//          (Booking's own overlap check already prevents double booking), so a non-overlapping booking of the same slot
//          (e.g. 20:00-22:00 tomorrow vs 10:00-12:00 the day after) is not blocked from now until the first booking ends.
// Fix at:  src/Services/Booking/SmartParking.Booking.Application/Features/Reservations/Commands/CreatePendingReservation/CreatePendingReservationCommandHandler.cs
//          (step 7, ~line 135-143: HoldSlotAsync also runs when the slot is merely "Available");
//          src/Services/Booking/SmartParking.Booking.Application/Features/Reservations/Commands/ConfirmReservation/ConfirmReservationCommand.cs
//          (HoldSlotAsync until EndTime, ~line 82-89) and ConfirmReservationPayment/ConfirmReservationPaymentCommand.cs (~line 116-121)
// Owner:   Trần Đình Quốc Hưng (Create handler); caoducphat touched lines 118-140 per git blame
// Assumption (owner decides): "future" = starts more than 15 minutes from now, same threshold as the handler's startsSoon.
//          The Parking-side reaction to the hold is E2E; here the proof is that Booking asks Parking to hold at all.
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

public class B01_FutureBookingHoldTests
{
    /// <summary>A future reservation remains possible while the plate is currently parked.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Create_WhenBookingStartsTomorrow_ShouldNotHoldTheSlotNow()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddDays(1);

        var repo = new Mock<IReservationRepository>();
        repo.Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        repo.Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var gateway = new Mock<IParkingSlotGateway>();
        gateway.Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(slotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Z1", "car4", "Available", lotId, "Lot", true, true, string.Empty));
        gateway.Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync(PricingTerms.Default);
        gateway.Setup(g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "ok", "A-01", Guid.Empty, Guid.Empty));
        var sessions = new Mock<ISessionActivityClient>();
        sessions.Setup(x => x.HasActiveSessionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var handler = new CreatePendingReservationCommandHandler(
            repo.Object, gateway.Object, new Mock<IUnitOfWork>().Object, new Mock<INotificationSender>().Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance, sessions.Object);

        // Act
        await handler.Handle(
            new CreatePendingReservationCommand(userId, lotId, slotId, "51A-12345", "car4", start, start.AddHours(2)),
            CancellationToken.None);

        // Assert
        gateway.Verify(
            g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never,
            "B-01: a booking starting tomorrow still holds the slot in Parking right now, blocking every other window of that slot");
        sessions.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Confirm_WhenBookingStartsTomorrow_ShouldNotHoldTheSlotUntilItsEndTimeNow()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddDays(1);
        var reservation = ReservationFactory.Pending(userId, start, start.AddHours(2), total: 50_000);

        var repo = new Mock<IReservationRepository>();
        repo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        var gateway = new Mock<IParkingSlotGateway>();
        var handler = new ConfirmReservationCommandHandler(
            repo.Object, gateway.Object, new Mock<IUnitOfWork>().Object, new Mock<INotificationSender>().Object);

        // Act
        await handler.Handle(new ConfirmReservationCommand(reservation.Id, 50_000m), CancellationToken.None);

        // Assert
        gateway.Verify(
            g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never,
            "B-01: confirming a booking that starts tomorrow holds the slot from now until its EndTime");
    }
}
