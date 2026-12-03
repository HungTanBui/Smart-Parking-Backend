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
using SmartParking.Booking.API.Middlewares;
using SmartParking.Booking.Application.Common.Options;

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
        _slotGatewayMock
            .Setup(g => g.HasAcceptedLotPolicyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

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

    /// <summary>When Parking refuses the hold, the saved reservation is marked Failed and the request fails.</summary>
    /// <returns>The completed test.</returns>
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

    /// <summary>A valid booking starting soon is saved as Pending, its slot is held and the customer is notified.</summary>
    /// <returns>The completed test.</returns>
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

    /// <summary>A booking that starts later than the hold window is saved without holding the slot now (B-01).</summary>
    /// <returns>The completed test.</returns>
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

    /// <summary>Sets up a bookable slot, the default tariff and a successful hold, and builds a booking starting in five minutes.</summary>
    /// <param name="userId">Booking customer.</param>
    /// <param name="lotId">Requested lot.</param>
    /// <param name="slotId">Requested slot.</param>
    /// <returns>The command.</returns>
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

    /// <summary>Rejects future reservations while the requested or only slot is still occupied.</summary>
    /// <param name="chooseSpecificSlot">Whether the customer picked the slot explicitly.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_WhenOnlySlotIsOccupied_ShouldRejectFutureBooking(bool chooseSpecificSlot)
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var occupiedSlot = new BookableSlotInfo(
            slotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "car4", "Occupied",
            lotId, "Bãi A", true, false, "Ô đỗ hiện không ở trạng thái sẵn sàng.");

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(occupiedSlot);
        _slotGatewayMock
            .Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { occupiedSlot });
        _reservationRepoMock
            .Setup(r => r.GetBusySlotIdsAsync(lotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, chooseSpecificSlot ? slotId : null, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(3), DateTime.UtcNow.AddHours(5));

        var act = () => _handler.Handle(cmd, CancellationToken.None);

        var error = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        error.ErrorCode.Should().Be(chooseSpecificSlot ? ErrorCodes.CODE_SLOT_NOT_AVAILABLE : ErrorCodes.CODE_NO_SLOT_AVAILABLE);
        _reservationRepoMock.Verify(r => r.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()), Times.Never);
        _slotGatewayMock.Verify(
            g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// A customer who has not accepted the lot's policy in force gets 400 POLICY_NOT_ACCEPTED,
    /// and nothing is picked, held or saved.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Handle_WhenPolicyNotAccepted_ShouldThrowPolicyNotAccepted_WithoutHoldingOrSaving()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        _slotGatewayMock
            .Setup(g => g.HasAcceptedLotPolicyAsync(userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var act = () => _handler.Handle(ValidCommand(userId, lotId), CancellationToken.None);

        var thrown = await act.Should().ThrowAsync<BusinessRuleException>();
        thrown.Which.ErrorCode.Should().Be("POLICY_NOT_ACCEPTED");
        thrown.Which.Message.Should().Be("Vui lòng đọc và đồng ý chính sách bãi đỗ trước khi đặt chỗ.");
        ErrorExceptionHandler.GetStatusCode(thrown.Which).Should().Be(400);
        VerifyNothingPickedHeldOrSaved();
    }

    /// <summary>
    /// When Parking cannot answer the policy check the reservation is refused (fail closed) with the same
    /// error as the other Parking calls, and nothing is picked, held or saved.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Handle_WhenParkingUnreachableForPolicyCheck_ShouldThrowServiceUnavailable_WithoutHoldingOrSaving()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        _slotGatewayMock
            .Setup(g => g.HasAcceptedLotPolicyAsync(userId, lotId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("Không thể kết nối đến dịch vụ quản lý bãi đỗ xe."));

        var act = () => _handler.Handle(ValidCommand(userId, lotId), CancellationToken.None);

        var thrown = await act.Should().ThrowAsync<ServiceUnavailableException>();
        ErrorExceptionHandler.GetStatusCode(thrown.Which).Should().Be(500);
        VerifyNothingPickedHeldOrSaved();
    }

    /// <summary>
    /// The existing "active pending reservation" rule still runs first: the policy is not even asked.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Handle_WhenActivePendingExists_ShouldKeepItsError_BeforeThePolicyCheck()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _slotGatewayMock
            .Setup(g => g.HasAcceptedLotPolicyAsync(userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var act = () => _handler.Handle(ValidCommand(userId, lotId), CancellationToken.None);

        // Sprint5 now reports this rule as a ConflictException (team change); only the order is checked here.
        (await act.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be("ACTIVE_RESERVATION_EXISTS");
        _slotGatewayMock.Verify(
            g => g.HasAcceptedLotPolicyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A lot Parking does not know (null) skips the policy check, so the old steps report it as before
    /// (here: the slot is not found, 404).
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Handle_WhenLotUnknownToParking_ShouldFallThroughToTheExistingSlotError()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        _slotGatewayMock
            .Setup(g => g.HasAcceptedLotPolicyAsync(userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((bool?)null);

        var act = () => _handler.Handle(ValidCommand(userId, lotId), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        _slotGatewayMock.Verify(
            g => g.GetBookableSlotAsync(It.IsAny<Guid>(), lotId, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The policy is checked for the booking customer and the requested lot.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Handle_ShouldAskParkingAboutTheCallerAndTheRequestedLot()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();

        var act = () => _handler.Handle(ValidCommand(userId, lotId), CancellationToken.None);

        // The default slot mock returns null, so the flow continues to the existing 404.
        await act.Should().ThrowAsync<NotFoundException>();
        _slotGatewayMock.Verify(g => g.HasAcceptedLotPolicyAsync(userId, lotId, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// With BOOKING_REQUIRE_POLICY_CONSENT=false Parking is not asked about the policy and the reservation goes
    /// through the old flow, even for a customer who has not accepted it.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Handle_WhenPolicyConsentSwitchedOff_ShouldNotAskParking_AndRunTheOldFlow()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var handler = new CreatePendingReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotGatewayMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance,
            _sessionActivity.Object,
            options: new BookingOptions { RequirePolicyConsent = false });
        _slotGatewayMock
            .Setup(g => g.HasAcceptedLotPolicyAsync(userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", floorId, 1, zoneId, "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));
        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);
        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "Giữ ô đỗ thành công.", "A-01", floorId, zoneId));

        var result = await handler.Handle(
            new CreatePendingReservationCommand(userId, lotId, slotId, "51A-12345", "car4",
                DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2)),
            CancellationToken.None);

        result.Status.Should().Be("Pending");
        _slotGatewayMock.Verify(
            g => g.HasAcceptedLotPolicyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _slotGatewayMock.Verify(
            g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The switch defaults to on.
    /// </summary>
    [Fact]
    public void BookingOptions_RequirePolicyConsent_DefaultsToTrue()
    {
        new BookingOptions().RequirePolicyConsent.Should().BeTrue();
    }

    /// <summary>
    /// Verifies EV charging bays reject gas-only vehicles while accepting both EV and Hybrid vehicles.
    /// </summary>
    /// <param name="engineType">Vehicle engine type returned by Vehicle gRPC.</param>
    /// <param name="slotType">Target parking slot type.</param>
    /// <param name="expectedAllowed">Whether reservation creation is expected to succeed.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData("gas/oil", "EV", false)]
    [InlineData("ev", "EV", true)]
    [InlineData("hybrid", "EV", true)]
    [InlineData("hybrid", "Standard", true)]
    [InlineData("gas/oil", "Standard", true)]
    [InlineData("ev", "Standard", true)]
    public async Task Handle_EnforcesVehicleEngineSlotCompatibility_GivingHybridBothPrivileges(
        string engineType, string slotType, bool expectedAllowed)
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var vehicleClient = new Mock<IVehicleOwnershipClient>();
        vehicleClient.Setup(v => v.GetEngineTypeByPlateAsync("51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(engineType);

        var handler = new CreatePendingReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotGatewayMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance,
            _sessionActivity.Object,
            options: new BookingOptions { RequirePolicyConsent = false },
            vehicleClient: vehicleClient.Object);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, slotType == "EV" ? "EV-01" : "A-01", floorId, 1, zoneId, "Zone A", slotType, "Available", lotId, "Bãi A", true, true, string.Empty));
        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);
        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "OK", slotType == "EV" ? "EV-01" : "A-01", floorId, zoneId));

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", engineType, DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        if (expectedAllowed)
        {
            var result = await handler.Handle(cmd, CancellationToken.None);
            result.Status.Should().Be("Pending");
        }
        else
        {
            var act = () => handler.Handle(cmd, CancellationToken.None);
            var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
            ex.ErrorCode.Should().Be(ErrorCodes.CODE_VEHICLE_SLOT_TYPE_MISMATCH);
            _reservationRepoMock.Verify(r => r.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    /// <summary>
    /// Verifies automatic slot assignment skips EV bays for gas vehicles while allowing Hybrid vehicles to use EV bays.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Handle_AutoPickFreeSlot_SkipsEvForGasAndAllowsEvForHybrid()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var evSlotId = Guid.NewGuid();
        var stdSlotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var vehicleClient = new Mock<IVehicleOwnershipClient>();
        var handler = new CreatePendingReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotGatewayMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance,
            _sessionActivity.Object,
            options: new BookingOptions { RequirePolicyConsent = false },
            vehicleClient: vehicleClient.Object);

        _reservationRepoMock
            .Setup(r => r.GetBusySlotIdsAsync(lotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        // Only EV slot available -> gas vehicle must fail with NO_SLOT_AVAILABLE, Hybrid succeeds
        var evOnlySlots = new List<BookableSlotInfo>
        {
            new(evSlotId, "EV-01", floorId, 0, zoneId, "EV", "EV", "Available", lotId, "Bãi A", true, true, string.Empty)
        };
        _slotGatewayMock
            .Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(evOnlySlots);

        vehicleClient.Setup(v => v.GetEngineTypeByPlateAsync("51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync("gas/oil");

        var gasAct = () => handler.Handle(new CreatePendingReservationCommand(
            userId, lotId, null, "51A-12345", "gas/oil", DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2)), CancellationToken.None);
        (await gasAct.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_NO_SLOT_AVAILABLE);

        vehicleClient.Setup(v => v.GetEngineTypeByPlateAsync("51A-67890", It.IsAny<CancellationToken>()))
            .ReturnsAsync("hybrid");
        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(evSlotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-67890", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "OK", "EV-01", floorId, zoneId));

        var hybridRes = await handler.Handle(new CreatePendingReservationCommand(
            userId, lotId, null, "51A-67890", "hybrid", DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2)), CancellationToken.None);
        hybridRes.SlotCode.Should().Be("EV-01");

        // When Standard + EV are free for gas, gas picks Standard
        _slotGatewayMock
            .Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new(evSlotId, "A-01", floorId, 0, zoneId, "EV", "EV", "Available", lotId, "Bãi A", true, true, string.Empty),
                new(stdSlotId, "B-01", floorId, 0, zoneId, "Standard", "Standard", "Available", lotId, "Bãi A", true, true, string.Empty)
            ]);
        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(stdSlotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "OK", "B-01", floorId, zoneId));

        var gasRes = await handler.Handle(new CreatePendingReservationCommand(
            userId, lotId, null, "51A-12345", "gas/oil", DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2)), CancellationToken.None);
        gasRes.SlotCode.Should().Be("B-01");
    }

    /// <summary>
    /// Builds a valid hourly command for a specific slot starting in five minutes.
    /// </summary>
    /// <param name="userId">Booking customer.</param>
    /// <param name="lotId">Requested lot.</param>
    /// <returns>The command.</returns>
    private static CreatePendingReservationCommand ValidCommand(Guid userId, Guid lotId) => new(
        userId, lotId, Guid.NewGuid(), "51A-12345", "car4",
        DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

    /// <summary>
    /// Asserts that no slot was looked up or held and no reservation was written.
    /// </summary>
    private void VerifyNothingPickedHeldOrSaved()
    {
        _slotGatewayMock.Verify(
            g => g.GetBookableSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Never);
        _slotGatewayMock.Verify(
            g => g.GetSlotsOfLotAsync(It.IsAny<Guid>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        _slotGatewayMock.Verify(
            g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _reservationRepoMock.Verify(r => r.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
