// Bug: B-03
// Expected: booking a slot that belongs to another lot is a 4xx domain error (slot not found / not bookable), never an
//          unhandled exception that surfaces as HTTP 500.
// Fix at:  src/Services/Booking/SmartParking.Booking.Infrastructure/GrpcClients/ParkingSlotGateway.cs:51
//          (Guid.Parse(response.SlotId) throws FormatException because Parking answers Found=true with an empty SlotId
//          when the slot is in a different lot: ParkingLotGrpcUseCases.cs ~line 419-421)
// Owner:   Trần Đình Quốc Hưng
using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.ParkingLot;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "B-03")]
public class B03_SlotOfOtherLotTests
{
    private static AsyncUnaryCall<T> Call<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    [Fact]
    public async Task GetBookableSlotAsync_WhenSlotBelongsToAnotherLot_ShouldNotThrow()
    {
        // Arrange: this is exactly what Parking's GetBookableSlot rpc returns for a slot of a different lot
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(c => c.GetBookableSlotAsync(It.IsAny<GetBookableSlotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new GetBookableSlotResponse
            {
                Found = true,
                IsBookable = false,
                SlotId = string.Empty,
                Reason = "Ô đỗ không thuộc bãi đỗ xe đã chọn."
            }));
        var gateway = new ParkingSlotGateway(client.Object, NullLogger<ParkingSlotGateway>.Instance);

        // Act
        var result = default(SmartParking.Booking.Application.Interfaces.BookableSlotInfo);
        var error = await Record.ExceptionAsync(async () => result = await gateway.GetBookableSlotAsync(Guid.NewGuid(), Guid.NewGuid()));

        // Assert
        error.Should().BeNull("B-03: gateway threw {0}; the API turns it into HTTP 500 instead of a 4xx slot error", error?.GetType().Name);
        (result is null || !result.IsBookable).Should().BeTrue("a slot of another lot must come back as missing or not bookable");
    }
}
