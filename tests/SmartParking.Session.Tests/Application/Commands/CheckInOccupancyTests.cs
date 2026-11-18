using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.API.Middlewares;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

public class CheckInOccupancyTests
{
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IParkingLotGrpcGateway> _parking = new();
    private readonly Mock<IPrepaidBookingLookup> _bookings = new();

    /// <summary>Arranges a successful occupation of the actual slot.</summary>
    public CheckInOccupancyTests()
    {
        _parking.Setup(x => x.OccupySlotAsync(It.IsAny<Guid?>(), "Z", It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "ok", _slotId, "Z", _lotId, SessionPricingSnapshot.Default));
        _parking.Setup(x => x.ReleaseSlotHoldAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    /// <summary>Creates the check-in handler.</summary>
    /// <returns>The handler.</returns>
    private ConfirmCheckInCommandHandler Handler() => new(_sessions.Object, _unitOfWork.Object,
        Mock.Of<ISessionImageStorage>(), _parking.Object, Mock.Of<IVehicleGrpcGateway>(), Mock.Of<INotificationSender>(),
        NullLogger<ConfirmCheckInCommandHandler>.Instance, _bookings.Object);

    /// <summary>Creates a check-in command scoped to the lot.</summary>
    /// <returns>The command.</returns>
    private ConfirmCheckInCommand Command() => new("51A-12345", "Z", 99, true, null, null, null, ParkingLotId: _lotId);

    /// <summary>Occupancy is rejected before changing Parking and maps to HTTP 409.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupiedSlot_RejectsBeforeOccupying()
    {
        _sessions.Setup(x => x.HasActiveSessionOnSlotAsync(_lotId, "Z", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var act = () => Handler().Handle(Command(), CancellationToken.None);

        var error = (await act.Should().ThrowAsync<SlotOccupiedException>()).Which;
        ErrorExceptionHandler.GetStatusCode(error).Should().Be(409);
        error.Message.Should().Contain("Ô đỗ đã có xe");
        _parking.Verify(x => x.OccupySlotAsync(It.IsAny<Guid?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>The same slot code in a different lot must remain usable.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task SameCodeInOtherLot_DoesNotConflict()
    {
        _sessions.Setup(x => x.HasActiveSessionOnSlotAsync(It.Is<Guid>(id => id != _lotId), "Z", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await Handler().Handle(Command(), CancellationToken.None);

        result.ParkingLotId.Should().Be(_lotId);
        _sessions.Verify(x => x.HasActiveSessionOnSlotAsync(_lotId, "Z", It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    /// <summary>A unique-index loser cannot release the winner's occupied slot.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConcurrentSlotConflict_DoesNotReleaseWinner()
    {
        _unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new SlotOccupiedException());

        var act = () => Handler().Handle(Command(), CancellationToken.None);

        await act.Should().ThrowAsync<SlotOccupiedException>();
        _parking.Verify(x => x.ReleaseSlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Check-in keeps the booking and actual slot, releasing only a different booked slot after save.</summary>
    /// <param name="sameSlot">Whether the driver uses the booked slot.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BookingSlot_IsReleasedOnlyWhenDifferent(bool sameSlot)
    {
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RES-1", 50000, sameSlot ? _slotId : Guid.NewGuid());
        _bookings.Setup(x => x.FindAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(booking);
        var saved = false;
        _unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).Callback(() => saved = true).ReturnsAsync(1);
        _parking.Setup(x => x.ReleaseSlotHoldAsync(booking.SlotId!.Value, booking.ReservationId, It.IsAny<string?>(), CancellationToken.None))
            .Callback(() => saved.Should().BeTrue()).ReturnsAsync(true);
        ParkingSession? added = null;
        _sessions.Setup(x => x.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()))
            .Callback<ParkingSession, CancellationToken>((session, _) => added = session).Returns(Task.CompletedTask);

        await Handler().Handle(Command(), CancellationToken.None);

        added!.ReservationId.Should().Be(booking.ReservationId);
        added.SlotId.Should().Be(_slotId);
        added.SlotCode.Should().Be("Z");
        _parking.Verify(x => x.ReleaseSlotHoldAsync(booking.SlotId!.Value, booking.ReservationId, It.IsAny<string?>(), CancellationToken.None), sameSlot ? Times.Never() : Times.Once());
    }

    /// <summary>A saved check-in remains successful if the old hold release needs a worker retry.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task HoldReleaseFailure_DoesNotUndoCheckIn()
    {
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RES-1", 50000, Guid.NewGuid());
        _bookings.Setup(x => x.FindAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(booking);
        _parking.Setup(x => x.ReleaseSlotHoldAsync(booking.SlotId!.Value, booking.ReservationId, It.IsAny<string?>(), CancellationToken.None)).ThrowsAsync(new IOException("offline"));

        var result = await Handler().Handle(Command(), CancellationToken.None);

        result.SlotCode.Should().Be("Z");
        _parking.Verify(x => x.ReleaseSlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
