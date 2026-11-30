using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application;

/// <summary>
/// Tests for slot use cases in <see cref="ParkingLotGrpcUseCases"/>.
/// </summary>
public class SlotUseCasesTests
{
    /// <summary>
    /// Verifies <see cref="GetSlotsOfLotForGrpcHandler"/> maps slots with and without navigation properties.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ParkingLotGrpcUseCases_MapsSlotOfLotItemsWithAndWithoutNavigation()
    {
        var lot = ParkingLot.Create("LOT-GRPC", "gRPC Lot", "Address", 10);
        var floor = ParkingFloor.Create(lot.Id, 1, "Floor 1", "F1", "1", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A");

        var slotWithNav = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "1-A01", 1, 0, 0, 0, 0, SlotType.EV);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))!.SetValue(slotWithNav, floor);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slotWithNav, zone);

        var slotWithoutNav = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "1-A02", 2, 0, 0, 0, 0);

        var lotRepo = new Mock<IParkingLotRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        lotRepo.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        slotRepo.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([slotWithNav, slotWithoutNav]);

        var handler = new GetSlotsOfLotForGrpcHandler(lotRepo.Object, slotRepo.Object);
        var result = await handler.Handle(new GetSlotsOfLotForGrpcQuery(lot.Id, null), CancellationToken.None);

        result.Should().NotBeNull();
        result!.Slots.Should().HaveCount(2);
        result.Slots[0].FloorNumber.Should().Be(1);
        result.Slots[0].ZoneName.Should().Be("Zone A");
        result.Slots[1].FloorNumber.Should().Be(0);
        result.Slots[1].ZoneName.Should().BeEmpty();
    }
}
