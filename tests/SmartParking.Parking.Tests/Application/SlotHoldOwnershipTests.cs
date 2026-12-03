using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Features.Slots.Commands.ReleaseExpiredSlotHolds;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Application;

/// <summary>
/// Unit tests verifying reservation-level slot hold ownership across acquire, release, and expiration cleanup.
/// </summary>
public class SlotHoldOwnershipTests
{
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ILotStatusChangedNotifier> _notifierMock = new();

    private static ParkingSlot CreateSlot(string code = "A01")
    {
        return ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), code, 1, 0, 0, 0, 0);
    }

    private HoldSlotCommandHandler CreateHoldHandler() =>
        new(_slotRepoMock.Object, _unitOfWorkMock.Object, _notifierMock.Object);

    private ReleaseSlotHoldCommandHandler CreateReleaseHandler() =>
        new(_slotRepoMock.Object, _unitOfWorkMock.Object, _notifierMock.Object);

    /// <summary>
    /// Verifies that holding an available slot stamps <see cref="ParkingSlot.ReservedByReservationId"/>
    /// and notifies SignalR subscribers.
    /// </summary>
    [Fact]
    public async Task HoldSlot_WhenSlotAvailable_AcquiresAndStampsReservationId()
    {
        var slot = CreateSlot();
        var reservationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var until = DateTime.UtcNow.AddMinutes(15);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        _slotRepoMock.Setup(r => r.TryAcquireOrExtendHoldSqlAsync(
                slot.Id, reservationId, userId, "51A-123.45", null, until, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await CreateHoldHandler().Handle(
            new HoldSlotCommand(slot.Id, userId, "51A-123.45", until, reservationId),
            CancellationToken.None);

        result.Success.Should().BeTrue();
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByReservationId.Should().Be(reservationId);
        slot.ReservedByUserId.Should().Be(userId);
        _notifierMock.Verify(n => n.NotifySlotStatusChangedAsync(It.IsAny<ParkingSlotDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that another reservation cannot steal or overwrite an active hold owned by a different reservation.
    /// </summary>
    [Fact]
    public async Task HoldSlot_WhenHeldByAnotherReservation_RefusesAndPreservesOwner()
    {
        var slot = CreateSlot();
        var ownerReservationId = Guid.NewGuid();
        var otherReservationId = Guid.NewGuid();
        var ownerUserId = Guid.NewGuid();
        slot.MarkAsReserved(ownerUserId, "51A-111.11", DateTime.UtcNow.AddMinutes(15), ownerReservationId);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateHoldHandler().Handle(
            new HoldSlotCommand(slot.Id, Guid.NewGuid(), "51A-222.22", DateTime.UtcNow.AddMinutes(30), otherReservationId),
            CancellationToken.None);

        result.Success.Should().BeFalse();
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByReservationId.Should().Be(ownerReservationId);
        _slotRepoMock.Verify(r => r.TryAcquireOrExtendHoldSqlAsync(
            It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that the owning reservation can idempotently extend an active hold deadline.
    /// </summary>
    [Fact]
    public async Task HoldSlot_WhenHeldBySameReservation_ExtendsDeadline()
    {
        var slot = CreateSlot();
        var reservationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var firstUntil = DateTime.UtcNow.AddMinutes(10);
        var extendedUntil = DateTime.UtcNow.AddMinutes(45);
        slot.MarkAsReserved(userId, "51A-123.45", firstUntil, reservationId);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        _slotRepoMock.Setup(r => r.TryAcquireOrExtendHoldSqlAsync(
                slot.Id, reservationId, userId, "51A-123.45", null, extendedUntil, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await CreateHoldHandler().Handle(
            new HoldSlotCommand(slot.Id, userId, "51A-123.45", extendedUntil, reservationId),
            CancellationToken.None);

        result.Success.Should().BeTrue();
        slot.ReservedUntil.Should().Be(extendedUntil);
        slot.ReservedByReservationId.Should().Be(reservationId);
    }

    /// <summary>
    /// Verifies that a legacy hold without <see cref="ParkingSlot.ReservedByReservationId"/> can only be adopted
    /// when both user and normalized plate match, rejecting mismatched callers.
    /// </summary>
    [Fact]
    public async Task HoldSlot_WhenLegacyHoldWithoutReservationId_AdoptsOnlyMatchingUserAndPlate()
    {
        var slot = CreateSlot();
        var ownerUserId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var until = DateTime.UtcNow.AddMinutes(25);
        slot.MarkAsReserved(ownerUserId, "51A-123.45", DateTime.UtcNow.AddMinutes(10), reservationId: null);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var wrongPlateResult = await CreateHoldHandler().Handle(
            new HoldSlotCommand(slot.Id, ownerUserId, "51A-999.99", until, reservationId),
            CancellationToken.None);

        wrongPlateResult.Success.Should().BeFalse();
        slot.ReservedByReservationId.Should().BeNull();

        _slotRepoMock.Setup(r => r.TryAcquireOrExtendHoldSqlAsync(
                slot.Id, reservationId, ownerUserId, "51A12345", "51A-123.45", until, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var matchingResult = await CreateHoldHandler().Handle(
            new HoldSlotCommand(slot.Id, ownerUserId, "51A12345", until, reservationId),
            CancellationToken.None);

        matchingResult.Success.Should().BeTrue();
        slot.ReservedByReservationId.Should().Be(reservationId);
    }

    /// <summary>
    /// Verifies that holding an occupied slot that stores no plate is refused as busy.
    /// </summary>
    [Fact]
    public async Task HoldSlot_WhenOccupiedWithoutStoredPlate_ReturnsFailure()
    {
        var slot = CreateSlot("A03");
        var reservationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var until = DateTime.UtcNow.AddMinutes(15);
        slot.UpdateStatus(SlotStatus.Occupied, plateNumber: null);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateHoldHandler().Handle(
            new HoldSlotCommand(slot.Id, userId, "51A-123.45", until, reservationId),
            CancellationToken.None);

        result.Success.Should().BeFalse();
        slot.Status.Should().Be(SlotStatus.Occupied);
        _slotRepoMock.Verify(r => r.TryAcquireOrExtendHoldSqlAsync(
            It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that a legacy hold without a reservation id releases when the expected plate matches after normalization.
    /// </summary>
    [Fact]
    public async Task ReleaseSlotHold_LegacyHoldMatchingNormalizedPlate_Releases()
    {
        var slot = CreateSlot("A04");
        slot.MarkAsReserved(Guid.NewGuid(), "51A-123.45", DateTime.UtcNow.AddMinutes(20), reservationId: null);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        _slotRepoMock.Setup(r => r.TryReleaseHoldSqlAsync(
                slot.Id, null, "51A-123.45", SlotStatus.Available, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await CreateReleaseHandler().Handle(
            new ReleaseSlotHoldCommand(slot.Id, ExpectedPlate: "51a12345", ReservationId: null),
            CancellationToken.None);

        result.Success.Should().BeTrue();
        slot.Status.Should().Be(SlotStatus.Available);
        slot.CurrentPlateNumber.Should().BeNull();
    }

    /// <summary>
    /// Verifies that a lost atomic SQL acquire race causes <see cref="HoldSlotCommandHandler"/> to return failure.
    /// </summary>
    [Fact]
    public async Task HoldSlot_WhenSqlConditionalUpdateReturnsFalse_ReturnsFailureWithoutNotifying()
    {
        var slot = CreateSlot();
        var reservationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var until = DateTime.UtcNow.AddMinutes(15);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        _slotRepoMock.Setup(r => r.TryAcquireOrExtendHoldSqlAsync(
                slot.Id, reservationId, userId, "51A-123.45", null, until, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await CreateHoldHandler().Handle(
            new HoldSlotCommand(slot.Id, userId, "51A-123.45", until, reservationId),
            CancellationToken.None);

        result.Success.Should().BeFalse();
        slot.Status.Should().Be(SlotStatus.Available);
        _notifierMock.Verify(n => n.NotifySlotStatusChangedAsync(It.IsAny<ParkingSlotDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that releasing a hold owned by the caller resets the slot to available and a second release is idempotent.
    /// </summary>
    [Fact]
    public async Task ReleaseSlotHold_WhenReservationMatches_ReleasesAndSecondCallIsIdempotent()
    {
        var slot = CreateSlot();
        var reservationId = Guid.NewGuid();
        slot.MarkAsReserved(Guid.NewGuid(), "51A-123.45", DateTime.UtcNow.AddMinutes(15), reservationId);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        _slotRepoMock.Setup(r => r.TryReleaseHoldSqlAsync(
                slot.Id, reservationId, null, SlotStatus.Available, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = CreateReleaseHandler();
        var first = await handler.Handle(new ReleaseSlotHoldCommand(slot.Id, ReservationId: reservationId), CancellationToken.None);
        var second = await handler.Handle(new ReleaseSlotHoldCommand(slot.Id, ReservationId: reservationId), CancellationToken.None);

        first.Success.Should().BeTrue();
        second.Success.Should().BeTrue();
        slot.Status.Should().Be(SlotStatus.Available);
        slot.ReservedByReservationId.Should().BeNull();
        _notifierMock.Verify(n => n.NotifySlotStatusChangedAsync(It.IsAny<ParkingSlotDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that releasing a slot using another reservation's identifier leaves the active owner's hold untouched.
    /// </summary>
    [Fact]
    public async Task ReleaseSlotHold_WhenHeldByAnotherReservation_RefusesAndPreservesActiveOwner()
    {
        var slot = CreateSlot();
        var ownerReservationA = Guid.NewGuid();
        var unrelatedReservationB = Guid.NewGuid();
        slot.MarkAsReserved(Guid.NewGuid(), "51A-111.11", DateTime.UtcNow.AddMinutes(15), ownerReservationA);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateReleaseHandler().Handle(
            new ReleaseSlotHoldCommand(slot.Id, ReservationId: unrelatedReservationB),
            CancellationToken.None);

        result.Success.Should().BeFalse();
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByReservationId.Should().Be(ownerReservationA);
        _slotRepoMock.Verify(r => r.TryReleaseHoldSqlAsync(
            It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<SlotStatus>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that a late release for an earlier reservation does not disturb a newer reservation holding the slot.
    /// </summary>
    [Fact]
    public async Task ReleaseSlotHold_StaleReleaseAfterReassignment_DoesNotEvictNewReservation()
    {
        var slot = CreateSlot();
        var oldReservationA = Guid.NewGuid();
        var newReservationC = Guid.NewGuid();
        slot.MarkAsReserved(Guid.NewGuid(), "51A-333.33", DateTime.UtcNow.AddMinutes(20), newReservationC);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateReleaseHandler().Handle(
            new ReleaseSlotHoldCommand(slot.Id, ReservationId: oldReservationA),
            CancellationToken.None);

        result.Success.Should().BeFalse();
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByReservationId.Should().Be(newReservationC);
    }

    /// <summary>
    /// Verifies that a late hold release never overwrites an already-occupied vehicle slot.
    /// </summary>
    [Fact]
    public async Task ReleaseSlotHold_WhenSlotOccupied_ReturnsSuccessWithoutModifyingSlot()
    {
        var slot = CreateSlot();
        slot.UpdateStatus(SlotStatus.Occupied, "51A-444.44", Guid.NewGuid(), DateTime.UtcNow.AddHours(2));

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var result = await CreateReleaseHandler().Handle(
            new ReleaseSlotHoldCommand(slot.Id, ReservationId: Guid.NewGuid()),
            CancellationToken.None);

        result.Success.Should().BeTrue();
        slot.Status.Should().Be(SlotStatus.Occupied);
        slot.CurrentPlateNumber.Should().Be("51A-444.44");
        _slotRepoMock.Verify(r => r.TryReleaseHoldSqlAsync(
            It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<SlotStatus>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that a lost SQL conditional release race leaves in-memory state untouched and skips SignalR notifications.
    /// </summary>
    [Fact]
    public async Task ReleaseSlotHold_WhenSqlConditionalUpdateReturnsFalse_ReturnsFailureWithoutNotifying()
    {
        var slot = CreateSlot();
        var reservationId = Guid.NewGuid();
        slot.MarkAsReserved(Guid.NewGuid(), "51A-123.45", DateTime.UtcNow.AddMinutes(15), reservationId);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        _slotRepoMock.Setup(r => r.TryReleaseHoldSqlAsync(
                slot.Id, reservationId, null, SlotStatus.Available, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await CreateReleaseHandler().Handle(
            new ReleaseSlotHoldCommand(slot.Id, ReservationId: reservationId),
            CancellationToken.None);

        result.Success.Should().BeFalse();
        slot.Status.Should().Be(SlotStatus.Reserved);
        _notifierMock.Verify(n => n.NotifySlotStatusChangedAsync(It.IsAny<ParkingSlotDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that the expired hold cleanup worker skips history and SignalR broadcast if an atomic SQL release detects concurrent modification.
    /// </summary>
    [Fact]
    public async Task ReleaseExpiredHolds_WhenSqlConditionalReleaseFailsConcurrently_SkipsHistoryAndSignalR()
    {
        var clock = new FakeTimeProvider();
        var nowUtc = new DateTimeOffset(2026, 11, 23, 3, 0, 0, TimeSpan.Zero);
        clock.Set(nowUtc);

        var slot = CreateSlot();
        var reservationId = Guid.NewGuid();
        var expiredUntil = nowUtc.UtcDateTime.AddMinutes(-5);
        slot.MarkAsReserved(Guid.NewGuid(), "51A-555.55", expiredUntil, reservationId);

        _slotRepoMock.Setup(r => r.GetExpiredReservedSlotsAsync(nowUtc.UtcDateTime, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { slot });
        _slotRepoMock.Setup(r => r.TryReleaseExpiredHoldSqlAsync(
                slot.Id, reservationId, expiredUntil, nowUtc.UtcDateTime, SlotStatus.Available, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var handler = new ReleaseExpiredSlotHoldsCommandHandler(
            _slotRepoMock.Object,
            _unitOfWorkMock.Object,
            _notifierMock.Object,
            clock,
            NullLogger<ReleaseExpiredSlotHoldsCommandHandler>.Instance);

        var count = await handler.Handle(new ReleaseExpiredSlotHoldsCommand(), CancellationToken.None);

        count.Should().Be(0);
        _slotRepoMock.Verify(r => r.AddStatusHistoryAsync(It.IsAny<SlotStatusHistory>(), It.IsAny<CancellationToken>()), Times.Never);
        _notifierMock.Verify(n => n.NotifySlotStatusChangedAsync(It.IsAny<ParkingSlotDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
