using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Features.Reservations.Commands.HoldUpcomingReservations;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Tests.BugRepro;

namespace SmartParking.Booking.Tests.Application;

public class HoldUpcomingReservationsTests
{
    private readonly Mock<IReservationRepository> _repo = new();
    private readonly Mock<IParkingSlotGateway> _parking = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Mock<ISessionActivityClient> _sessions = new();
    private readonly Guid _lotId = Guid.NewGuid();

    /// <summary>Creates a handler with isolated dependencies.</summary>
    /// <returns>The handler.</returns>
    private HoldUpcomingReservationsHandler Handler() => new(_repo.Object, _parking.Object, Mock.Of<IUnitOfWork>(),
        _notifications.Object, NullLogger<HoldUpcomingReservationsHandler>.Instance, _sessions.Object);

    /// <summary>The worker releases a parked car's old hold instead of recreating it.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Handle_WhenAlreadyParked_ReleasesOldHoldWithoutReholdingOrMoving()
    {
        var reservation = Upcoming();
        _sessions.Setup(x => x.IsParkedUnderReservationAsync(reservation.PlateNumber, reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _parking.Setup(x => x.ReleaseSlotHoldForPlateAsync(reservation.SlotId, reservation.Id, reservation.PlateNumber, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var held = await Handler().Handle(new HoldUpcomingReservationsCommand(), CancellationToken.None);

        held.Should().Be(0);
        _parking.Verify(x => x.ReleaseSlotHoldForPlateAsync(reservation.SlotId, reservation.Id, reservation.PlateNumber, It.IsAny<CancellationToken>()), Times.Once);
        _parking.VerifyNoOtherCalls();
    }

    private Reservation Upcoming()
    {
        var r = ReservationFactory.Confirmed(Guid.NewGuid(), DateTime.UtcNow.AddMinutes(10), DateTime.UtcNow.AddHours(2), lotId: _lotId);
        _repo.Setup(x => x.GetConfirmedStartingBetweenAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<Reservation> { r });
        _repo.Setup(x => x.GetByIdAsync(r.Id, It.IsAny<CancellationToken>())).ReturnsAsync(r);
        _repo.Setup(x => x.GetBusySlotIdsAsync(_lotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(new HashSet<Guid> { r.SlotId });
        return r;
    }

    private static BookableSlotInfo Slot(Guid id, string code, string status = "Available") =>
        new(id, code, Guid.NewGuid(), 1, Guid.NewGuid(), "Z", "car4", status, Guid.Empty, "Lot", true, true, string.Empty);

    [Fact]
    public async Task Handle_WhenBookedSlotIsStillTaken_ShouldMoveToAFreeSlotAndTellTheDriver()
    {
        // Arrange
        var r = Upcoming();
        var original = r.SlotId;
        var freeId = Guid.NewGuid();
        _parking.Setup(p => p.HoldSlotAsync(original, r.Id, It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SlotHoldResult(false, "Ô đang có xe", "A-01", Guid.Empty, Guid.Empty));
        _parking.Setup(p => p.HoldSlotAsync(freeId, r.Id, It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SlotHoldResult(true, "ok", "B-02", Guid.Empty, Guid.Empty));
        _parking.Setup(p => p.GetSlotsOfLotAsync(_lotId, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<BookableSlotInfo> { Slot(original, "A-01", "Occupied"), Slot(freeId, "B-02") });

        // Act
        var held = await Handler().Handle(new HoldUpcomingReservationsCommand(), CancellationToken.None);

        // Assert
        held.Should().Be(1);
        r.SlotId.Should().Be(freeId);
        _notifications.Verify(n => n.SendAsync(It.Is<NotificationMessage>(m => m.Title.Contains("đổi")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenNoSlotIsFree_ShouldKeepTheBookingAndTellTheDriverToSeeStaff()
    {
        // Arrange
        var r = Upcoming();
        _parking.Setup(p => p.HoldSlotAsync(It.IsAny<Guid>(), r.Id, It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SlotHoldResult(false, "Ô đang có xe", "A-01", Guid.Empty, Guid.Empty));
        _parking.Setup(p => p.GetSlotsOfLotAsync(_lotId, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<BookableSlotInfo>());

        // Act
        var held = await Handler().Handle(new HoldUpcomingReservationsCommand(), CancellationToken.None);

        // Assert
        held.Should().Be(0);
        _notifications.Verify(n => n.SendAsync(It.Is<NotificationMessage>(m => m.Title.Contains("chưa sẵn sàng")), It.IsAny<CancellationToken>()), Times.Once);
    }
}
