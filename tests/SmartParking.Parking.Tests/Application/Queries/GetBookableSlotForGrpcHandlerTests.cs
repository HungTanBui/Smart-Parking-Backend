using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Queries;

public class GetBookableSlotForGrpcHandlerTests
{
    /// <summary>Checks gRPC bookability returns actual slot metadata and distinguishes live holds from expired ones.</summary>
    /// <param name="liveHold">Whether a reservation hold is still live.</param>
    /// <returns>The handler assertion task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetBookableSlot_ReservedSlot_UsesHoldExpiry(bool liveHold)
    {
        var lot = ParkingLot.Create("lot", "Lot", "Address");
        var slot = ParkingSlot.Create(lot.Id, Guid.NewGuid(), Guid.NewGuid(), "A1", 1, 0, 0, 0, 0);
        slot.MarkAsReserved(Guid.NewGuid(), "51A12345", DateTime.UtcNow.AddHours(liveHold ? 1 : -1));
        var slots = new Mock<IParkingSlotRepository>(); var lots = new Mock<IParkingLotRepository>();
        slots.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        lots.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        var result = await new GetBookableSlotForGrpcHandler(slots.Object, lots.Object).Handle(new(slot.Id, lot.Id), default);
        result.Found.Should().BeTrue(); result.IsBookable.Should().Be(!liveHold); result.SlotId.Should().Be(slot.Id); result.ParkingLotName.Should().Be("Lot");
        result.CurrentStatus.Should().Be("Reserved"); result.FloorNumber.Should().Be(0);
        if (liveHold) result.Reason.Should().NotBeEmpty(); else result.Reason.Should().BeEmpty();
    }
}
