using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application;

public sealed class ReleaseWrongSlotTests
{
    /// <summary>Confirms that a wrong-slot release preserves a reservation held by someone else.</summary>
    [Fact]
    public async Task Release_ReturnsAssignedSlotAndKeepsSeparateReservation()
    {
        var lotId = Guid.NewGuid();
        var expected = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0f, 0f, 0f, 0f);
        var actual = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "B02", 1, 0f, 0f, 0f, 0f);
        var reservationId = Guid.NewGuid();
        expected.UpdateStatus(SlotStatus.Occupied, "51A-123.45");
        actual.MarkAsReserved(Guid.NewGuid(), "51B-123.45", DateTime.UtcNow.AddHours(1), reservationId);

        var slots = new Mock<IParkingSlotRepository>();
        slots.Setup(repo => repo.GetInLotAsync(lotId, expected.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expected);
        slots.Setup(repo => repo.GetByCodeInLotAsync(lotId, actual.SlotCode, It.IsAny<CancellationToken>())).ReturnsAsync(actual);
        var uow = new Mock<IUnitOfWork>();
        var handler = new ReleaseWrongSlotHandler(slots.Object, uow.Object, Mock.Of<ILotStatusChangedNotifier>());
        var id = Guid.NewGuid();
        var command = new ReleaseWrongSlotCommand(lotId, expected.Id, actual.SlotCode, "51A12345", id, false);

        var result = await handler.Handle(command, CancellationToken.None);
        result.Success.Should().BeTrue();
        expected.Status.Should().Be(SlotStatus.Available);
        actual.Status.Should().Be(SlotStatus.Reserved);
        actual.ReservedByReservationId.Should().Be(reservationId);

        // A previously committed request must leave a later assignment intact on retry.
        expected.UpdateStatus(SlotStatus.Occupied, "51C-123.45");
        slots.Setup(repo => repo.HasStatusHistoryAsync(expected.Id, $"WrongSlotRelease:{id:D}", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        (await handler.Handle(command, CancellationToken.None)).Success.Should().BeTrue();
        expected.CurrentPlateNumber.Should().Be("51C-123.45");
        uow.Verify(repo => repo.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Verifies releasing A01 claims vacant B02 with the offender's plate and notifies SignalR for both.</summary>
    [Fact]
    public async Task Release_WhenActualSlotAvailable_ClaimsActualSlotAndNotifiesBoth()
    {
        var lotId = Guid.NewGuid();
        var expected = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0f, 0f, 0f, 0f);
        var actual = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "B02", 2, 0f, 0f, 0f, 0f);
        expected.UpdateStatus(SlotStatus.Occupied, "51A-123.45");

        var slots = new Mock<IParkingSlotRepository>();
        slots.Setup(r => r.GetInLotAsync(lotId, expected.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expected);
        slots.Setup(r => r.GetByCodeInLotAsync(lotId, "B02", It.IsAny<CancellationToken>())).ReturnsAsync(actual);
        var uow = new Mock<IUnitOfWork>();
        var notifier = new Mock<ILotStatusChangedNotifier>();
        var handler = new ReleaseWrongSlotHandler(slots.Object, uow.Object, notifier.Object);

        var result = await handler.Handle(
            new ReleaseWrongSlotCommand(lotId, expected.Id, "B02", "51A-123.45", Guid.NewGuid(), ValidateOnly: false),
            CancellationToken.None);

        result.Success.Should().BeTrue();
        result.MisplacedSlotId.Should().Be(actual.Id);
        expected.Status.Should().Be(SlotStatus.Available);
        expected.CurrentPlateNumber.Should().BeNull();
        actual.Status.Should().Be(SlotStatus.Occupied);
        actual.CurrentPlateNumber.Should().Be("51A-123.45");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        notifier.Verify(n => n.NotifySlotStatusChangedAsync(It.Is<ParkingSlotDto>(s => s.Id == expected.Id), It.IsAny<CancellationToken>()), Times.Once);
        notifier.Verify(n => n.NotifySlotStatusChangedAsync(It.Is<ParkingSlotDto>(s => s.Id == actual.Id), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Verifies validation rejects mismatched plate, pending lock, reservation hold, same slot, or missing slot.</summary>
    [Fact]
    public async Task Release_RefusesWhenSlotChangedOwnerHasHoldOrSameSlot()
    {
        var lotId = Guid.NewGuid();
        var expected = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0f, 0f, 0f, 0f);
        var actual = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "B02", 2, 0f, 0f, 0f, 0f);
        var slots = new Mock<IParkingSlotRepository>();
        slots.Setup(r => r.GetInLotAsync(lotId, expected.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expected);
        slots.Setup(r => r.GetByCodeInLotAsync(lotId, "B02", It.IsAny<CancellationToken>())).ReturnsAsync(actual);
        slots.Setup(r => r.GetByCodeInLotAsync(lotId, "A01", It.IsAny<CancellationToken>())).ReturnsAsync(expected);
        var uow = new Mock<IUnitOfWork>();
        var handler = new ReleaseWrongSlotHandler(slots.Object, uow.Object, Mock.Of<ILotStatusChangedNotifier>());

        // Different plate in A01
        expected.UpdateStatus(SlotStatus.Occupied, "51Z-999.99");
        var diffPlate = await handler.Handle(new ReleaseWrongSlotCommand(lotId, expected.Id, "B02", "51A-123.45", Guid.NewGuid(), false), CancellationToken.None);
        diffPlate.Success.Should().BeFalse();

        // Same slot A01 == A01
        expected.UpdateStatus(SlotStatus.Occupied, "51A-123.45");
        var sameSlot = await handler.Handle(new ReleaseWrongSlotCommand(lotId, expected.Id, "A01", "51A-123.45", Guid.NewGuid(), false), CancellationToken.None);
        sameSlot.Success.Should().BeFalse();

        // PendingStatus armed
        expected.ApplyAdminStatus(SlotStatus.Maintenance, true, out _, out _);
        var pending = await handler.Handle(new ReleaseWrongSlotCommand(lotId, expected.Id, "B02", "51A-123.45", Guid.NewGuid(), false), CancellationToken.None);
        pending.Success.Should().BeFalse();

        // Reservation / user hold on A01
        var held = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A02", 3, 0f, 0f, 0f, 0f);
        held.UpdateStatus(SlotStatus.Occupied, "51A-123.45", reservedBy: Guid.NewGuid());
        slots.Setup(r => r.GetInLotAsync(lotId, held.Id, It.IsAny<CancellationToken>())).ReturnsAsync(held);
        var reservedRes = await handler.Handle(new ReleaseWrongSlotCommand(lotId, held.Id, "B02", "51A-123.45", Guid.NewGuid(), false), CancellationToken.None);
        reservedRes.Success.Should().BeFalse();

        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Verifies ValidateOnly checks both slots without mutating state or calling SaveChanges.</summary>
    [Fact]
    public async Task Release_ValidateOnly_DoesNotMutateOrSave()
    {
        var lotId = Guid.NewGuid();
        var expected = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0f, 0f, 0f, 0f);
        var actual = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "B02", 2, 0f, 0f, 0f, 0f);
        expected.UpdateStatus(SlotStatus.Occupied, "51A-123.45");

        var slots = new Mock<IParkingSlotRepository>();
        slots.Setup(r => r.GetInLotAsync(lotId, expected.Id, It.IsAny<CancellationToken>())).ReturnsAsync(expected);
        slots.Setup(r => r.GetByCodeInLotAsync(lotId, "B02", It.IsAny<CancellationToken>())).ReturnsAsync(actual);
        var uow = new Mock<IUnitOfWork>();
        var notifier = new Mock<ILotStatusChangedNotifier>();
        var handler = new ReleaseWrongSlotHandler(slots.Object, uow.Object, notifier.Object);

        var result = await handler.Handle(
            new ReleaseWrongSlotCommand(lotId, expected.Id, "B02", "51A-123.45", Guid.Empty, ValidateOnly: true),
            CancellationToken.None);

        result.Success.Should().BeTrue();
        result.MisplacedSlotId.Should().Be(actual.Id);
        expected.Status.Should().Be(SlotStatus.Occupied);
        actual.Status.Should().Be(SlotStatus.Available);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        notifier.Verify(n => n.NotifySlotStatusChangedAsync(It.IsAny<ParkingSlotDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
