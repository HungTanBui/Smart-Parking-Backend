using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.ChangeParkingLotStatus;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.CreateParkingLot;
using SmartParking.Parking.Application.Features.ParkingStructure.Slots;
using SmartParking.Parking.Application.Features.ParkingStructure.Zones;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application;

/// <summary>
/// Unit tests verifying mandatory penalty area guards across lot creation, opening, slot updates/deletes, and zone updates.
/// </summary>
public class PenaltyAreaGuardTests
{
    /// <summary>
    /// Verifies creating a lot with status Open is rejected because a new lot has zero effective penalty slots.
    /// </summary>
    [Fact]
    public async Task CreateParkingLot_WithOpenStatus_ThrowsBusinessRuleException()
    {
        var lotRepo = new Mock<IParkingLotRepository>();
        var pricingRepo = new Mock<ILotPricingRepository>();
        var uow = new Mock<IUnitOfWork>();
        var handler = new CreateParkingLotHandler(lotRepo.Object, pricingRepo.Object, uow.Object);

        var command = CreateLotCommand(status: "Open");

        var act = () => handler.Handle(command, CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        ex.Message.Should().Be(ErrorCodes.MSG_LOT_PENALTY_SLOT_REQUIRED_TO_OPEN);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies creating a lot without an explicit status defaults it to Closed.
    /// </summary>
    [Fact]
    public async Task CreateParkingLot_WithoutStatus_DefaultsToClosed()
    {
        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.ActiveNameAddressExistsAsync(It.IsAny<string>(), It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        lotRepo.Setup(r => r.GetCodesWithPrefixAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<string>());

        var pricingRepo = new Mock<ILotPricingRepository>();
        var uow = new Mock<IUnitOfWork>();
        var handler = new CreateParkingLotHandler(lotRepo.Object, pricingRepo.Object, uow.Object);

        var result = await handler.Handle(CreateLotCommand(status: null), CancellationToken.None);

        result.Status.Should().Be(ParkingLotStatus.Closed.ToString());
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies opening a Closed lot without any effective penalty slot is rejected with the required error code and message.
    /// </summary>
    [Fact]
    public async Task ChangeParkingLotStatus_OpenWithoutPenaltySlot_Rejected()
    {
        var lot = ParkingLot.Create("LOT-GUARD-1", "Guard Lot 1", "Address 1", initialStatus: ParkingLotStatus.Closed);
        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.CountEffectivePenaltySlotsAsync(lot.Id, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var uow = new Mock<IUnitOfWork>();
        var notifier = new Mock<ILotStatusChangedNotifier>();
        var handler = new ChangeParkingLotStatusHandler(lotRepo.Object, slotRepo.Object, uow.Object, notifier.Object);

        var act = () => handler.Handle(new ChangeParkingLotStatusCommand(lot.Id, Guid.NewGuid(), "Open", null), CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        ex.Message.Should().Be(ErrorCodes.MSG_LOT_PENALTY_SLOT_REQUIRED_TO_OPEN);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies opening a Closed lot succeeds when at least one effective penalty slot exists.
    /// </summary>
    [Fact]
    public async Task ChangeParkingLotStatus_OpenWithPenaltySlot_Allowed()
    {
        var lot = ParkingLot.Create("LOT-GUARD-2", "Guard Lot 2", "Address 2", initialStatus: ParkingLotStatus.Closed);
        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.CountEffectivePenaltySlotsAsync(lot.Id, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        slotRepo.Setup(r => r.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());

        var uow = new Mock<IUnitOfWork>();
        var notifier = new Mock<ILotStatusChangedNotifier>();
        var handler = new ChangeParkingLotStatusHandler(lotRepo.Object, slotRepo.Object, uow.Object, notifier.Object);

        var result = await handler.Handle(new ChangeParkingLotStatusCommand(lot.Id, Guid.NewGuid(), "Open", null), CancellationToken.None);

        result.Status.Should().Be(ParkingLotStatus.Open.ToString());
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies un-flagging the last individual penalty slot of an Open lot is rejected.
    /// </summary>
    [Fact]
    public async Task UpdateSlot_RemovingLastPenaltySlotOfOpenLot_Rejected()
    {
        var lot = ParkingLot.Create("LOT-GUARD-3", "Guard Lot 3", "Address 3", initialStatus: ParkingLotStatus.Open);
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A", isPenaltyZone: false);
        var slot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "G-A01", 1, 0f, 0f, 0f, 0f);
        slot.SetPenaltySlot(true);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slot, zone);

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);

        var floorRepo = new Mock<IParkingFloorRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetInLotAsync(lot.Id, slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        slotRepo.Setup(r => r.CountEffectivePenaltySlotsAsync(lot.Id, slot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var uow = new Mock<IUnitOfWork>();
        var handler = new UpdateSlotHandler(lotRepo.Object, floorRepo.Object, slotRepo.Object, uow.Object);

        var act = () => handler.Handle(
            new UpdateSlotCommand(lot.Id, slot.Id, Guid.NewGuid(), "Standard", false, null, null, null, null, IsPenaltySlot: false),
            CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        ex.Message.Should().Be(ErrorCodes.MSG_CANNOT_REMOVE_LAST_PENALTY_SLOT);
        slot.IsPenaltySlot.Should().BeTrue();
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies un-flagging one penalty slot of an Open lot is allowed when another effective penalty slot remains.
    /// </summary>
    [Fact]
    public async Task UpdateSlot_RemovingPenaltySlotOfOpenLotWhenAnotherRemains_Allowed()
    {
        var lot = ParkingLot.Create("LOT-GUARD-4", "Guard Lot 4", "Address 4", initialStatus: ParkingLotStatus.Open);
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A", isPenaltyZone: false);
        var slot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "G-A01", 1, 0f, 0f, 0f, 0f);
        slot.SetPenaltySlot(true);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slot, zone);

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);

        var floorRepo = new Mock<IParkingFloorRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetInLotAsync(lot.Id, slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        slotRepo.Setup(r => r.CountEffectivePenaltySlotsAsync(lot.Id, slot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var uow = new Mock<IUnitOfWork>();
        var handler = new UpdateSlotHandler(lotRepo.Object, floorRepo.Object, slotRepo.Object, uow.Object);

        var result = await handler.Handle(
            new UpdateSlotCommand(lot.Id, slot.Id, Guid.NewGuid(), "Standard", false, null, null, null, null, IsPenaltySlot: false),
            CancellationToken.None);

        result.IsPenaltySlot.Should().BeFalse();
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies un-flagging the last penalty slot is allowed when the lot is Closed.
    /// </summary>
    [Fact]
    public async Task UpdateSlot_RemovingLastPenaltySlotOfClosedLot_Allowed()
    {
        var lot = ParkingLot.Create("LOT-GUARD-5", "Guard Lot 5", "Address 5", initialStatus: ParkingLotStatus.Closed);
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A", isPenaltyZone: false);
        var slot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "G-A01", 1, 0f, 0f, 0f, 0f);
        slot.SetPenaltySlot(true);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slot, zone);

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);

        var floorRepo = new Mock<IParkingFloorRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetInLotAsync(lot.Id, slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var uow = new Mock<IUnitOfWork>();
        var handler = new UpdateSlotHandler(lotRepo.Object, floorRepo.Object, slotRepo.Object, uow.Object);

        var result = await handler.Handle(
            new UpdateSlotCommand(lot.Id, slot.Id, Guid.NewGuid(), "Standard", false, null, null, null, null, IsPenaltySlot: false),
            CancellationToken.None);

        result.IsPenaltySlot.Should().BeFalse();
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies un-flagging the last penalty zone of an Open lot is rejected when no other penalty slots remain.
    /// </summary>
    [Fact]
    public async Task UpdateZone_UnflaggingLastPenaltyZoneOfOpenLot_Rejected()
    {
        var lot = ParkingLot.Create("LOT-GUARD-6", "Guard Lot 6", "Address 6", initialStatus: ParkingLotStatus.Open);
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "P", "Zone P", isPenaltyZone: true);

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);

        var floorRepo = new Mock<IParkingFloorRepository>();
        var zoneRepo = new Mock<IParkingZoneRepository>();
        zoneRepo.Setup(r => r.GetAsync(lot.Id, zone.Id, It.IsAny<CancellationToken>())).ReturnsAsync(zone);

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.CountEffectivePenaltySlotsAsync(lot.Id, null, zone.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var uow = new Mock<IUnitOfWork>();
        var handler = new UpdateZoneHandler(lotRepo.Object, floorRepo.Object, zoneRepo.Object, slotRepo.Object, uow.Object);

        var act = () => handler.Handle(
            new UpdateZoneCommand(lot.Id, zone.Id, Guid.NewGuid(), "Zone P", null, IsPenaltyZone: false),
            CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        ex.Message.Should().Be(ErrorCodes.MSG_CANNOT_REMOVE_LAST_PENALTY_SLOT);
        zone.IsPenaltyZone.Should().BeTrue();
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies un-flagging a penalty zone of an Open lot is allowed when another effective penalty slot remains.
    /// </summary>
    [Fact]
    public async Task UpdateZone_UnflaggingPenaltyZoneOfOpenLotWhenIndividualPenaltySlotRemains_Allowed()
    {
        var lot = ParkingLot.Create("LOT-GUARD-7", "Guard Lot 7", "Address 7", initialStatus: ParkingLotStatus.Open);
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "P", "Zone P", isPenaltyZone: true);

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);

        var floorRepo = new Mock<IParkingFloorRepository>();
        var zoneRepo = new Mock<IParkingZoneRepository>();
        zoneRepo.Setup(r => r.GetAsync(lot.Id, zone.Id, It.IsAny<CancellationToken>())).ReturnsAsync(zone);

        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.CountEffectivePenaltySlotsAsync(lot.Id, null, zone.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);

        var uow = new Mock<IUnitOfWork>();
        var handler = new UpdateZoneHandler(lotRepo.Object, floorRepo.Object, zoneRepo.Object, slotRepo.Object, uow.Object);

        var result = await handler.Handle(
            new UpdateZoneCommand(lot.Id, zone.Id, Guid.NewGuid(), "Zone P", null, IsPenaltyZone: false),
            CancellationToken.None);

        result.IsPenaltyZone.Should().BeFalse();
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies deleting the last effective penalty slot of an Open lot is rejected.
    /// </summary>
    [Fact]
    public async Task DeleteSlot_DeletingLastPenaltySlotOfOpenLot_Rejected()
    {
        var lot = ParkingLot.Create("LOT-GUARD-8", "Guard Lot 8", "Address 8", initialStatus: ParkingLotStatus.Open);
        var floor = ParkingFloor.Create(lot.Id, 0, "Floor 0", "G", "G", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A", isPenaltyZone: false);
        var slot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "G-A01", 1, 0f, 0f, 0f, 0f);
        slot.SetPenaltySlot(true);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slot, zone);

        var lotRepo = new Mock<IParkingLotRepository>();
        lotRepo.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);

        var floorRepo = new Mock<IParkingFloorRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        slotRepo.Setup(r => r.GetInLotAsync(lot.Id, slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        slotRepo.Setup(r => r.CountEffectivePenaltySlotsAsync(lot.Id, slot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var uow = new Mock<IUnitOfWork>();
        var handler = new DeleteSlotHandler(lotRepo.Object, floorRepo.Object, slotRepo.Object, uow.Object);

        var act = () => handler.Handle(new DeleteSlotCommand(lot.Id, slot.Id, Guid.NewGuid()), CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_LOT_PENALTY_SLOT_REQUIRED);
        ex.Message.Should().Be(ErrorCodes.MSG_CANNOT_REMOVE_LAST_PENALTY_SLOT);
        slot.IsActive.Should().BeTrue();
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static CreateParkingLotCommand CreateLotCommand(string? status) => new(
        AdminId: Guid.NewGuid(),
        Code: "test-lot",
        Name: "Test Lot",
        Address: "123 Test Street",
        Description: null,
        Latitude: 10.77m,
        Longitude: 106.66m,
        EntranceLatitude: null,
        EntranceLongitude: null,
        Is24Hours: true,
        OpenTime: null,
        CloseTime: null,
        ContactPhone: null,
        HeightLimitMeters: null,
        IsCovered: false,
        Amenities: null,
        SearchRadiusMeters: null,
        SupportedVehicleTypes: null,
        ManagerId: null,
        Status: status);
}
