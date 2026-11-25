using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.HoldUpcomingReservations;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Unit tests verifying vehicle-type and slot-type compatibility for manual booking selection,
/// automatic slot picking, and upcoming hold reassignment.
/// </summary>
public class SlotCompatibilityAndReassignmentTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotGateway> _slotGatewayMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly Mock<ISessionActivityClient> _sessionActivityMock = new();

    /// <summary>
    /// Initializes shared baseline gateway defaults for compatibility tests.
    /// </summary>
    public SlotCompatibilityAndReassignmentTests()
    {
        _slotGatewayMock
            .Setup(g => g.HasAcceptedLotPolicyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);
        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "OK", "A-01", Guid.Empty, Guid.Empty));
        _reservationRepoMock
            .Setup(r => r.GetBusySlotIdsAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
    }

    private CreatePendingReservationCommandHandler CreatePendingHandler() =>
        new(
            _reservationRepoMock.Object,
            _slotGatewayMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance,
            _sessionActivityMock.Object);

    private HoldUpcomingReservationsHandler CreateHoldWorkerHandler() =>
        new(
            _reservationRepoMock.Object,
            _slotGatewayMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            NullLogger<HoldUpcomingReservationsHandler>.Instance,
            _sessionActivityMock.Object);

    private static BookableSlotInfo MakeSlot(Guid lotId, string code, string slotType, int floorNumber = 0, string status = "Available") =>
        new(Guid.NewGuid(), code, Guid.NewGuid(), floorNumber, Guid.NewGuid(), "Zone A", slotType, status, lotId, "Bãi xe A", true, true, string.Empty);

    /// <summary>
    /// Verifies that a regular gasoline car is blocked from manually selecting EV, Handicap, or SubscriptionOnly slots.
    /// </summary>
    /// <param name="slotType">Incompatible slot type string.</param>
    [Theory]
    [InlineData("EV")]
    [InlineData("Handicap")]
    [InlineData("SubscriptionOnly")]
    public async Task ManualSelection_RegularCarSelectingIncompatibleSpecialSlot_ThrowsBusinessRuleException(string slotType)
    {
        var lotId = Guid.NewGuid();
        var slot = MakeSlot(lotId, "S-01", slotType);
        _slotGatewayMock.Setup(g => g.GetBookableSlotAsync(slot.SlotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var start = DateTime.UtcNow.AddMinutes(5);
        var cmd = new CreatePendingReservationCommand(
            Guid.NewGuid(), lotId, slot.SlotId, "51A-123.45", "car4", start, start.AddHours(2));

        var act = () => CreatePendingHandler().Handle(cmd, CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
    }

    /// <summary>
    /// Verifies that an electric vehicle can manually choose either EV or Standard slots while still being rejected on Handicap slots.
    /// </summary>
    /// <param name="slotType">Candidate slot type.</param>
    /// <param name="expectedAllowed">Whether manual selection should succeed.</param>
    [Theory]
    [InlineData("EV", true)]
    [InlineData("Standard", true)]
    [InlineData("Handicap", false)]
    public async Task ManualSelection_EvVehicle_AllowsEvAndStandardButRejectsHandicap(string slotType, bool expectedAllowed)
    {
        var lotId = Guid.NewGuid();
        var slot = MakeSlot(lotId, "E-01", slotType);
        _slotGatewayMock.Setup(g => g.GetBookableSlotAsync(slot.SlotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var start = DateTime.UtcNow.AddMinutes(5);
        var cmd = new CreatePendingReservationCommand(
            Guid.NewGuid(), lotId, slot.SlotId, "51A-888.88", "ev", start, start.AddHours(2));

        var act = () => CreatePendingHandler().Handle(cmd, CancellationToken.None);

        if (expectedAllowed)
        {
            var res = await act();
            res.SlotCode.Should().Be("E-01");
        }
        else
        {
            await act.Should().ThrowAsync<BusinessRuleException>();
        }
    }

    /// <summary>
    /// Verifies that automatic slot picking for a regular car skips EV, VIP, Handicap, and SubscriptionOnly slots
    /// and assigns a compatible Standard slot.
    /// </summary>
    [Fact]
    public async Task AutoAssign_RegularCar_SkipsSpecialAndVipSlotsAndPicksStandard()
    {
        var lotId = Guid.NewGuid();
        var slots = new List<BookableSlotInfo>
        {
            MakeSlot(lotId, "EV-01", "EV"),
            MakeSlot(lotId, "VIP-01", "VIP"),
            MakeSlot(lotId, "HC-01", "Handicap"),
            MakeSlot(lotId, "SUB-01", "SubscriptionOnly"),
            MakeSlot(lotId, "A-02", "Standard")
        };
        _slotGatewayMock.Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slots);

        var start = DateTime.UtcNow.AddMinutes(5);
        var cmd = new CreatePendingReservationCommand(
            Guid.NewGuid(), lotId, null, "51A-123.45", "car4", start, start.AddHours(2));

        var result = await CreatePendingHandler().Handle(cmd, CancellationToken.None);

        result.SlotCode.Should().Be("A-02");
    }

    /// <summary>
    /// Verifies that automatic slot picking for an EV vehicle prioritizes EV slots before Standard slots
    /// and falls back to Standard when no EV slot is free.
    /// </summary>
    [Fact]
    public async Task AutoAssign_EvVehicle_PrefersEvOverStandardAndFallsBackToStandard()
    {
        var lotId = Guid.NewGuid();
        var withEvSlots = new List<BookableSlotInfo>
        {
            MakeSlot(lotId, "A-01", "Standard"),
            MakeSlot(lotId, "EV-01", "EV")
        };
        _slotGatewayMock.Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(withEvSlots);

        var start = DateTime.UtcNow.AddMinutes(5);
        var cmd = new CreatePendingReservationCommand(
            Guid.NewGuid(), lotId, null, "51A-999.01", "ev", start, start.AddHours(2));

        var preferredResult = await CreatePendingHandler().Handle(cmd, CancellationToken.None);
        preferredResult.SlotCode.Should().Be("EV-01");

        var fallbackSlots = new List<BookableSlotInfo>
        {
            MakeSlot(lotId, "HC-01", "Handicap"),
            MakeSlot(lotId, "A-03", "Standard")
        };
        _slotGatewayMock.Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(fallbackSlots);

        var fallbackResult = await CreatePendingHandler().Handle(cmd, CancellationToken.None);
        fallbackResult.SlotCode.Should().Be("A-03");
    }

    /// <summary>
    /// Verifies that hold reassignment (<see cref="HoldUpcomingReservationsHandler"/>) moves a regular vehicle
    /// to an available Standard slot rather than VIP, EV, Handicap, or SubscriptionOnly bays.
    /// </summary>
    [Fact]
    public async Task MoveToFreeSlot_RegularCar_SkipsSpecialAndVipSlotsAndMovesToStandard()
    {
        var lotId = Guid.NewGuid();
        var origSlotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddMinutes(10);
        var reservation = Reservation.CreatePending(
            lotId, Guid.NewGuid(), Guid.NewGuid(), origSlotId, "A-01",
            Guid.NewGuid(), "51A-222.33", "car4", start, start.AddHours(2), 50_000);
        reservation.MarkAsConfirmed();

        var vipSlot = MakeSlot(lotId, "VIP-01", "VIP");
        var evSlot = MakeSlot(lotId, "EV-01", "EV");
        var handicapSlot = MakeSlot(lotId, "HC-01", "Handicap");
        var subSlot = MakeSlot(lotId, "SUB-01", "SubscriptionOnly");
        var stdSlot = MakeSlot(lotId, "B-02", "Standard");

        _reservationRepoMock.Setup(r => r.GetConfirmedStartingBetweenAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Reservation> { reservation });
        _reservationRepoMock.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);
        _reservationRepoMock.Setup(r => r.GetBusySlotIdsAsync(lotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { origSlotId });

        _slotGatewayMock.Setup(g => g.HoldSlotAsync(origSlotId, reservation.Id, It.IsAny<DateTime>(), reservation.UserId, reservation.PlateNumber, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(false, "Busy", "A-01", Guid.Empty, Guid.Empty));
        _slotGatewayMock.Setup(g => g.HoldSlotAsync(stdSlot.SlotId, reservation.Id, It.IsAny<DateTime>(), reservation.UserId, reservation.PlateNumber, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "OK", "B-02", stdSlot.FloorId, stdSlot.ZoneId));
        _slotGatewayMock.Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookableSlotInfo> { vipSlot, evSlot, handicapSlot, subSlot, stdSlot });

        var held = await CreateHoldWorkerHandler().Handle(new HoldUpcomingReservationsCommand(), CancellationToken.None);

        held.Should().Be(1);
        reservation.SlotId.Should().Be(stdSlot.SlotId);
        reservation.SlotCode.Should().Be("B-02");
    }

    /// <summary>
    /// Verifies that hold reassignment for an EV vehicle prefers free EV bays ahead of Standard bays.
    /// </summary>
    [Fact]
    public async Task MoveToFreeSlot_EvVehicle_PrefersEvSlotOverStandard()
    {
        var lotId = Guid.NewGuid();
        var origSlotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddMinutes(10);
        var reservation = Reservation.CreatePending(
            lotId, Guid.NewGuid(), Guid.NewGuid(), origSlotId, "EV-00",
            Guid.NewGuid(), "51A-777.88", "ev", start, start.AddHours(2), 50_000);
        reservation.MarkAsConfirmed();

        var stdSlot = MakeSlot(lotId, "A-02", "Standard");
        var evSlot = MakeSlot(lotId, "EV-01", "EV");

        _reservationRepoMock.Setup(r => r.GetConfirmedStartingBetweenAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Reservation> { reservation });
        _reservationRepoMock.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);
        _reservationRepoMock.Setup(r => r.GetBusySlotIdsAsync(lotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { origSlotId });

        _slotGatewayMock.Setup(g => g.HoldSlotAsync(origSlotId, reservation.Id, It.IsAny<DateTime>(), reservation.UserId, reservation.PlateNumber, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(false, "Busy", "EV-00", Guid.Empty, Guid.Empty));
        _slotGatewayMock.Setup(g => g.HoldSlotAsync(evSlot.SlotId, reservation.Id, It.IsAny<DateTime>(), reservation.UserId, reservation.PlateNumber, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "OK", "EV-01", evSlot.FloorId, evSlot.ZoneId));
        _slotGatewayMock.Setup(g => g.GetSlotsOfLotAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookableSlotInfo> { stdSlot, evSlot });

        var held = await CreateHoldWorkerHandler().Handle(new HoldUpcomingReservationsCommand(), CancellationToken.None);

        held.Should().Be(1);
        reservation.SlotId.Should().Be(evSlot.SlotId);
        reservation.SlotCode.Should().Be("EV-01");
    }
}
