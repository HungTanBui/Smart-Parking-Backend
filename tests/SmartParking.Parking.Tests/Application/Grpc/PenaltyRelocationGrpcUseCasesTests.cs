using System.Reflection;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Grpc;

public class PenaltyRelocationGrpcUseCasesTests
{
    private static ParkingSlot CreateSlot(Guid lotId, Guid floorId, ParkingZone zone, string code, int number, SlotStatus status = SlotStatus.Available)
    {
        var slot = ParkingSlot.Create(lotId, floorId, zone.Id, code, number, 0, 0, 0, 0, SlotType.Standard, false, status);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slot, zone);
        return slot;
    }

    [Fact]
    public async Task AssignPenaltySlot_SelectsAvailablePenaltyZoneSlot_AndPlacesHold()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var normalZone = ParkingZone.Create(lotId, floorId, "A", "Khu A", isPenaltyZone: false);
        var penaltyZone = ParkingZone.Create(lotId, floorId, "P", "Khu phạt", isPenaltyZone: true);

        var misplaced = CreateSlot(lotId, floorId, normalZone, "G-A01", 1, SlotStatus.Available);
        var penaltySlot = CreateSlot(lotId, floorId, penaltyZone, "G-P01", 1, SlotStatus.Available);

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetSlotsByLotAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { misplaced, penaltySlot });
        slotRepo.Setup(r => r.GetByIdAsync(penaltySlot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(penaltySlot);

        var uow = new Mock<IUnitOfWork>();
        var handler = new AssignPenaltySlotForGrpcHandler(slotRepo.Object, uow.Object);

        var result = await handler.Handle(
            new AssignPenaltySlotForGrpcCommand(lotId, "G-A01", "51A-123.45"),
            CancellationToken.None);

        result.Success.Should().BeTrue();
        result.MisplacedSlotCode.Should().Be("G-A01");
        result.TargetPenaltySlotCode.Should().Be("G-P01");
        penaltySlot.Status.Should().Be(SlotStatus.Reserved);
        penaltySlot.ReservedByReservationId.Should().BeNull();
        penaltySlot.ReservedUntil.Should().BeNull();
        penaltySlot.CurrentPlateNumber.Should().Be("51A-123.45");
    }

    [Fact]
    public async Task AssignPenaltySlot_Fails_WhenNoPenaltyZoneSlotAvailable()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var normalZone = ParkingZone.Create(lotId, floorId, "A", "Khu A", isPenaltyZone: false);
        var misplaced = CreateSlot(lotId, floorId, normalZone, "G-A01", 1, SlotStatus.Available);

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetSlotsByLotAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { misplaced });

        var handler = new AssignPenaltySlotForGrpcHandler(slotRepo.Object, Mock.Of<IUnitOfWork>());

        var result = await handler.Handle(
            new AssignPenaltySlotForGrpcCommand(lotId, "G-A01", "51A-123.45"),
            CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("khu vực phạt");
    }

    [Fact]
    public async Task CompleteRelocation_OccupiesPenaltySlot_AndReleasesOriginalSlot()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var normalZone = ParkingZone.Create(lotId, floorId, "A", "Khu A", isPenaltyZone: false);
        var penaltyZone = ParkingZone.Create(lotId, floorId, "P", "Khu phạt", isPenaltyZone: true);

        var originalSlot = CreateSlot(lotId, floorId, normalZone, "G-A02", 2, SlotStatus.Occupied);
        originalSlot.UpdateStatus(SlotStatus.Occupied, "51A-123.45");
        var misplacedSlot = CreateSlot(lotId, floorId, normalZone, "G-A01", 1, SlotStatus.Available);
        var penaltySlot = CreateSlot(lotId, floorId, penaltyZone, "G-P01", 1, SlotStatus.Available);
        penaltySlot.HoldForPenalty("51A-123.45");

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetByIdAsync(penaltySlot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(penaltySlot);
        slotRepo.Setup(r => r.GetByIdAsync(originalSlot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(originalSlot);
        slotRepo.Setup(r => r.GetByIdAsync(misplacedSlot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(misplacedSlot);

        var handler = new CompleteRelocationForGrpcHandler(slotRepo.Object, Mock.Of<IUnitOfWork>());

        var result = await handler.Handle(
            new CompleteRelocationForGrpcCommand(lotId, originalSlot.Id, penaltySlot.Id, misplacedSlot.Id, "51A-123.45", Guid.NewGuid()),
            CancellationToken.None);

        result.Success.Should().BeTrue();
        penaltySlot.Status.Should().Be(SlotStatus.Occupied);
        penaltySlot.CurrentPlateNumber.Should().Be("51A-123.45");
        originalSlot.Status.Should().Be(SlotStatus.Available);
        misplacedSlot.Status.Should().Be(SlotStatus.Available);
    }

    [Fact]
    public async Task ReleasePenaltyHold_ReleasesInternalHold_AndIgnoresBookingReservation()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var penaltyZone = ParkingZone.Create(lotId, floorId, "P", "Khu phạt", isPenaltyZone: true);
        var penaltySlot = CreateSlot(lotId, floorId, penaltyZone, "G-P01", 1, SlotStatus.Available);
        penaltySlot.HoldForPenalty("51A-123.45");

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetByIdAsync(penaltySlot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(penaltySlot);

        var handler = new ReleasePenaltyHoldForGrpcHandler(slotRepo.Object, Mock.Of<IUnitOfWork>());

        var result = await handler.Handle(new ReleasePenaltyHoldForGrpcCommand(lotId, penaltySlot.Id), CancellationToken.None);

        result.Success.Should().BeTrue();
        penaltySlot.Status.Should().Be(SlotStatus.Available);
    }
}
