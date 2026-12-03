using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Parking.API.BackgroundServices;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Slots.Commands.ReleaseExpiredSlotHolds;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Application.Commands;

/// <summary>
/// Unit tests for <see cref="ReleaseExpiredSlotHoldsCommandHandler"/> and <see cref="ExpiredSlotHoldCleanupWorker"/>.
/// </summary>
public class ReleaseExpiredSlotHoldsHandlerTests
{
    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ILotStatusChangedNotifier> _notifierMock = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly ReleaseExpiredSlotHoldsCommandHandler _handler;

    /// <summary>
    /// Initializes a new instance of <see cref="ReleaseExpiredSlotHoldsHandlerTests"/>.
    /// </summary>
    public ReleaseExpiredSlotHoldsHandlerTests()
    {
        _clock.Set(new DateTimeOffset(2026, 11, 23, 2, 0, 0, TimeSpan.Zero));
        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _handler = new ReleaseExpiredSlotHoldsCommandHandler(
            _slotRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _notifierMock.Object,
            _clock,
            NullLogger<ReleaseExpiredSlotHoldsCommandHandler>.Instance);
    }

    /// <summary>
    /// Verifies that an expired reserved slot is reset to Available, recorded in history, saved, and broadcast via SignalR.
    /// </summary>
    [Fact]
    public async Task Handle_WhenExpiredReservedSlotExists_ShouldReleaseToAvailableRecordHistoryAndNotify()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A02", 2, 0, 0, 0, 0);
        slot.MarkAsReserved(Guid.NewGuid(), "30F-883.68", _clock.GetUtcNow().UtcDateTime.AddMinutes(-5));

        _slotRepositoryMock
            .Setup(r => r.GetExpiredReservedSlotsAsync(_clock.GetUtcNow().UtcDateTime, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { slot });

        var count = await _handler.Handle(new ReleaseExpiredSlotHoldsCommand(), CancellationToken.None);

        count.Should().Be(1);
        slot.Status.Should().Be(SlotStatus.Available);
        slot.ReservedUntil.Should().BeNull();
        slot.ReservedByUserId.Should().BeNull();
        slot.CurrentPlateNumber.Should().BeNull();

        _slotRepositoryMock.Verify(
            r => r.AddStatusHistoryAsync(
                It.Is<SlotStatusHistory>(h =>
                    h.SlotId == slot.Id &&
                    h.OldStatus == SlotStatus.Reserved &&
                    h.NewStatus == SlotStatus.Available &&
                    h.TriggeredBy == "System/HoldExpiration"),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _slotRepositoryMock.Verify(r => r.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _notifierMock.Verify(
            n => n.NotifySlotStatusChangedAsync(
                It.Is<ParkingSlotDto>(d => d.Id == slot.Id && d.Status == SlotStatus.Available),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that an armed Safety Switch pending status is honored when an expired reserved hold is released.
    /// </summary>
    [Fact]
    public async Task Handle_WhenExpiredReservedSlotHasPendingStatus_ShouldApplySafetySwitchAndNotify()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A03", 3, 0, 0, 0, 0);
        slot.MarkAsReserved(Guid.NewGuid(), "51A-111.11", _clock.GetUtcNow().UtcDateTime.AddMinutes(-1));
        slot.SetPendingStatus(SlotStatus.Maintenance);

        _slotRepositoryMock
            .Setup(r => r.GetExpiredReservedSlotsAsync(_clock.GetUtcNow().UtcDateTime, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { slot });

        var count = await _handler.Handle(new ReleaseExpiredSlotHoldsCommand(), CancellationToken.None);

        count.Should().Be(1);
        slot.Status.Should().Be(SlotStatus.Maintenance);
        slot.PendingStatus.Should().BeNull();
        slot.ReservedUntil.Should().BeNull();
        slot.ReservedByUserId.Should().BeNull();
        slot.CurrentPlateNumber.Should().BeNull();

        _slotRepositoryMock.Verify(
            r => r.AddStatusHistoryAsync(
                It.Is<SlotStatusHistory>(h =>
                    h.SlotId == slot.Id &&
                    h.OldStatus == SlotStatus.Reserved &&
                    h.NewStatus == SlotStatus.Maintenance),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _notifierMock.Verify(
            n => n.NotifySlotStatusChangedAsync(
                It.Is<ParkingSlotDto>(d => d.Id == slot.Id && d.Status == SlotStatus.Maintenance),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that zero expired slots skips saving and SignalR notifications.
    /// </summary>
    [Fact]
    public async Task Handle_WhenNoExpiredReservedSlotsExist_ShouldReturnZeroWithoutSavingOrNotifying()
    {
        _slotRepositoryMock
            .Setup(r => r.GetExpiredReservedSlotsAsync(_clock.GetUtcNow().UtcDateTime, 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ParkingSlot>());

        var count = await _handler.Handle(new ReleaseExpiredSlotHoldsCommand(), CancellationToken.None);

        count.Should().Be(0);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        _notifierMock.Verify(
            n => n.NotifySlotStatusChangedAsync(It.IsAny<ParkingSlotDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Verifies that <see cref="ExpiredSlotHoldCleanupWorker.ProcessExpiredSlotHoldsAsync"/> dispatches
    /// <see cref="ReleaseExpiredSlotHoldsCommand"/> through MediatR and returns the released count.
    /// </summary>
    [Fact]
    public async Task ExpiredSlotHoldCleanupWorker_ProcessExpiredSlotHoldsAsync_ShouldDispatchCommand()
    {
        var senderMock = new Mock<ISender>();
        senderMock
            .Setup(s => s.Send(It.IsAny<ReleaseExpiredSlotHoldsCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);

        var services = new ServiceCollection();
        services.AddScoped(_ => senderMock.Object);
        using var provider = services.BuildServiceProvider();

        var worker = new ExpiredSlotHoldCleanupWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ExpiredSlotHoldCleanupWorker>.Instance);

        var released = await worker.ProcessExpiredSlotHoldsAsync(CancellationToken.None);

        released.Should().Be(2);
        senderMock.Verify(
            s => s.Send(It.IsAny<ReleaseExpiredSlotHoldsCommand>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
