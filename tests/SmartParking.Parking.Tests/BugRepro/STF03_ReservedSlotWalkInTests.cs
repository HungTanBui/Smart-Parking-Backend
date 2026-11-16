// Bug STF-03 (Parking side): a walk-in vehicle must not take a slot reserved by a confirmed booking, and
// freeing a slot must not drop a reservation that is still active.
// Expected: OccupySlot refuses a plate other than the booked one and leaves the slot Reserved; ReleaseSlot returns
// a slot with an active reservation to Reserved instead of Available.
// Owner must change: ParkingLotGrpcUseCases.cs:228-237 (caoducphat, commit 70dbd6c) and/or UpdateSlotStatusCommand.cs handler (occupy/release paths).
// The Session half (ConfirmCheckInCommandHandler.cs:97-110, Bui Tan Hung) only forwards the plate, so the rule is tested here.
using MediatR;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Tests.API;
using SmartParking.Shared.Grpc.ParkingLot;
using Xunit;

namespace SmartParking.Parking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "STF-03")]
public class STF03_ReservedSlotWalkInTests
{
    private const string BookedPlate = "51H-123.45";
    private readonly Mock<IParkingLotRepository> _lots = new();
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly Mock<ILotPricingRepository> _pricing = new();
    private readonly ParkingLotGrpcService _service;
    private readonly ParkingLot _lot = ParkingLot.Create("LOT-STF3", "Bãi STF-03", "1 Đường A", 20);
    private readonly ParkingSlot _slot;

    public STF03_ReservedSlotWalkInTests()
    {
        _slot = ParkingSlot.Create(_lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A01", 1, 0, 0, 0, 0, SlotType.Standard, false);
        _lots.Setup(r => r.GetByIdAsync(_lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_lot);
        _slots.Setup(r => r.GetByCodeInLotAsync(_lot.Id, "A01", It.IsAny<CancellationToken>())).ReturnsAsync(_slot);
        _slots.Setup(r => r.GetInLotAsync(_lot.Id, _slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_slot);
        _slots.Setup(r => r.GetByIdAsync(_slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_slot);

        // Real handlers behind the real gRPC service, so the test holds wherever the fix puts the rule.
        var prepare = new PrepareOccupySlotHandler(
            _lots.Object, _slots.Object, _pricing.Object, new Mock<ILogger<PrepareOccupySlotHandler>>().Object);
        var update = new UpdateSlotStatusHandler(
            _slots.Object,
            new LotAccess(_lots.Object, new Mock<IStaffAssignmentRepository>().Object),
            new Mock<IUnitOfWork>().Object);
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<PrepareOccupySlotQuery>(), It.IsAny<CancellationToken>()))
            .Returns((PrepareOccupySlotQuery q, CancellationToken ct) => prepare.Handle(q, ct));
        sender.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .Returns((UpdateSlotStatusCommand c, CancellationToken ct) => update.Handle(c, ct));
        _service = new ParkingLotGrpcService(sender.Object, new Mock<ILogger<ParkingLotGrpcService>>().Object);
    }

    [Fact]
    public async Task OccupySlot_WhenSlotIsReservedForAnotherPlate_ShouldRefuseAndKeepReservation()
    {
        // Arrange
        _slot.MarkAsReserved(Guid.NewGuid(), BookedPlate, DateTime.UtcNow.AddMinutes(30));

        // Act
        var response = await _service.OccupySlot(
            new OccupySlotRequest { ParkingLotId = _lot.Id.ToString(), SessionId = Guid.NewGuid().ToString(), LicensePlate = "30A-999.99", SlotCode = "A01" },
            new TestServerCallContext());

        // Assert
        Assert.False(response.Success, "STF-03: a walk-in plate was accepted on a slot reserved for another vehicle");
        Assert.Equal(SlotStatus.Reserved, _slot.Status);
        Assert.NotNull(_slot.ReservedByUserId);
    }

    [Fact]
    public async Task ReleaseSlot_WhenReservationIsStillActive_ShouldReturnSlotToReservedNotAvailable()
    {
        // Arrange
        // State left by a vehicle that took a booked slot: occupied, reservation window still running.
        _slot.UpdateStatus(SlotStatus.Occupied, "30A-999.99", reservedBy: Guid.NewGuid(), reservedUntil: DateTime.UtcNow.AddMinutes(30));

        // Act
        var response = await _service.ReleaseSlot(
            new ReleaseSlotRequest { SlotId = _slot.Id.ToString(), SlotCode = "A01", ParkingLotId = _lot.Id.ToString(), BookingId = Guid.NewGuid().ToString() },
            new TestServerCallContext());

        // Assert
        Assert.True(response.Success);
        Assert.Equal(SlotStatus.Reserved, _slot.Status);
    }
}
