using SmartParking.Booking.Application.Common.Constants;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Tests.Application;

public class CreatePendingReservationHandlerTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotGateway> _slotGatewayMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly Mock<ISessionActivityClient> _sessionActivity = new();
    private readonly CreatePendingReservationCommandHandler _handler;

    /// <summary>Creates the handler with isolated service dependencies.</summary>
    public CreatePendingReservationHandlerTests()
    {
        _handler = new CreatePendingReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotGatewayMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance,
            _sessionActivity.Object);
    }

    /// <summary>A parked vehicle cannot take another place within the hold window.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Handle_WhenPlateCurrentlyParked_RejectsBeforeSavingOrHolding()
    {
        _sessionActivity.Setup(x => x.HasActiveSessionAsync("51A-12345", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var start = DateTime.UtcNow;
        var command = new CreatePendingReservationCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "51A-12345", "car4", start, start.AddHours(2));

        var act = () => _handler.Handle(command, CancellationToken.None);

        var error = (await act.Should().ThrowAsync<ConflictException>()).Which;
        error.ErrorCode.Should().Be("PLATE_CURRENTLY_PARKED");
        error.Message.Should().Contain("check-out");
        _reservationRepoMock.Verify(x => x.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()), Times.Never);
        _slotGatewayMock.VerifyNoOtherCalls();
    }

    /// <summary>Failure to verify occupancy cannot create a new reservation.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Handle_WhenSessionUnavailable_FailsClosed()
    {
        _sessionActivity.Setup(x => x.HasActiveSessionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("unavailable"));
        var start = DateTime.UtcNow.AddMinutes(5);
        var command = new CreatePendingReservationCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "51A-12345", "car4", start, start.AddHours(2));

        var act = () => _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<ServiceUnavailableException>();
        _reservationRepoMock.Verify(x => x.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()), Times.Never);
        _slotGatewayMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_WhenPlateAlreadyBookedForAnOverlappingWindow_ShouldThrowConflictBeforeTouchingSlots()
    {
        var userId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(1);
        _reservationRepoMock
            .Setup(r => r.FindOverlappingReservationForPlateAsync("51A-12345", start, start.AddHours(2), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SmartParking.Booking.Tests.BugRepro.ReservationFactory.Confirmed(userId, start.AddHours(2), start.AddHours(4)));

        var act = () => _handler.Handle(new CreatePendingReservationCommand(
            userId, Guid.NewGuid(), Guid.NewGuid(), "51A-12345", "car4", start, start.AddHours(2)), CancellationToken.None);

        var conflict = (await act.Should().ThrowAsync<ConflictException>()).Which;
        conflict.ErrorCode.Should().Be(ErrorCodes.CODE_PLATE_TIME_CONFLICT);
        // The client needs the blocking booking to guide the driver to cancel it (Owner 17/11).
        var blocking = conflict.Details.Should().BeOfType<SmartParking.Booking.Application.DTOs.ConflictingReservationDto>().Subject;
        blocking.CanCancel.Should().BeTrue();
        blocking.RefundPercent.Should().Be(100, "the old booking starts in 3 hours");
        _slotGatewayMock.Verify(g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenUserAlreadyHasActivePending_ShouldThrowConflict()
    {
        var userId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var cmd = new CreatePendingReservationCommand(
            userId, Guid.NewGuid(), Guid.NewGuid(), "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        var act = () => _handler.Handle(cmd, CancellationToken.None);
        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Handle_WhenSlotHasOverlappingBooking_ShouldThrowConflict()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        var act = () => _handler.Handle(cmd, CancellationToken.None);
        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Handle_WhenHoldSlotFails_ShouldMarkReservationAsFailedAndThrow()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        Reservation? savedReservation = null;

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        _reservationRepoMock
            .Setup(r => r.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()))
            .Callback<Reservation, CancellationToken>((r, _) => savedReservation = r)
            .Returns(Task.CompletedTask);

        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(false, "Ô đỗ hiện đang bận.", string.Empty, Guid.Empty, Guid.Empty));

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        var act = () => _handler.Handle(cmd, CancellationToken.None);
        await act.Should().ThrowAsync<BusinessRuleException>();

        savedReservation.Should().NotBeNull();
        savedReservation!.Status.Should().Be(ReservationStatus.Failed);
        savedReservation.FailureReason.Should().Be("Ô đỗ hiện đang bận.");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldSavePendingHoldSlotAndNotify()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", floorId, 1, zoneId, "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "Giữ ô đỗ thành công.", "A-01", floorId, zoneId));

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be("Pending");
        result.SlotCode.Should().Be("A-01");
        _notificationsMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenFutureBookingOnAvailableSlot_ShouldNotHoldTheSlotYet()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", floorId, 1, zoneId, "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "Giữ ô đỗ thành công.", "A-01", floorId, zoneId));

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddHours(4));

        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be("Pending");
        // Starts in 2 hours: holding now would block the slot for everyone until it ends (B-01).
        _slotGatewayMock.Verify(
            g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private CreatePendingReservationCommand ArrangeValidSoonBooking(Guid userId, Guid lotId, Guid slotId)
    {
        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));
        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);
        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "ok", "A-01", Guid.Empty, Guid.Empty));
        return new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4", DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));
    }

    /// <summary>DRV-01: when a concurrent request for the same slot was created first, this one fails and never holds.</summary>
    [Fact]
    public async Task Handle_WhenConcurrentEarlierBookingWonTheSlot_MarksSelfFailedAndThrowsSlotConflict()
    {
        var userId = Guid.NewGuid(); var lotId = Guid.NewGuid(); var slotId = Guid.NewGuid();
        var cmd = ArrangeValidSoonBooking(userId, lotId, slotId);
        Reservation? saved = null;
        _reservationRepoMock.Setup(r => r.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()))
            .Callback<Reservation, CancellationToken>((r, _) => saved = r);
        _reservationRepoMock.Setup(r => r.FindOtherLiveOverlapAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation self, CancellationToken _) =>
                SmartParking.Booking.Tests.BugRepro.ReservationFactory.Pending(Guid.NewGuid(), self.StartTime, self.EndTime, slotId: self.SlotId));

        var act = () => _handler.Handle(cmd, CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_TIME_CONFLICT);
        saved!.Status.Should().Be(ReservationStatus.Failed);
        _slotGatewayMock.Verify(g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>DRV-03: a lapsed Pending is expired on the spot instead of blocking the new booking.</summary>
    [Fact]
    public async Task Handle_WhenUserHasLapsedPending_RunsExpiryFirstThenCreates()
    {
        var userId = Guid.NewGuid(); var lotId = Guid.NewGuid(); var slotId = Guid.NewGuid();
        var cmd = ArrangeValidSoonBooking(userId, lotId, slotId);
        _reservationRepoMock.Setup(r => r.HasLapsedPendingReservationAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var sender = new Mock<MediatR.ISender>();
        var handler = new CreatePendingReservationCommandHandler(
            _reservationRepoMock.Object, _slotGatewayMock.Object, _unitOfWorkMock.Object, _notificationsMock.Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance, _sessionActivity.Object, sender.Object);

        var result = await handler.Handle(cmd, CancellationToken.None);

        result.Status.Should().Be("Pending");
        sender.Verify(s => s.Send(It.IsAny<SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations.ExpirePendingReservationsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenFutureBookingOnCurrentlyOccupiedSlotWithoutOverlap_ShouldSucceedWithoutPhysicalHold()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", floorId, 1, zoneId, "Zone A", "car4", "Occupied", lotId, "Bãi A", true, false, "Ô đỗ hiện không ở trạng thái sẵn sàng."));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(3), DateTime.UtcNow.AddHours(5));

        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be("Pending");
        result.SlotCode.Should().Be("A-01");
        _slotGatewayMock.Verify(
            g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
