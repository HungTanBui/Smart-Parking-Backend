using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Booking;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Session.Tests.Infrastructure;

public class CheckInGrpcGatewayTests
{
    /// <summary>Booking's existing response preserves the originally reserved slot.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task PrepaidLookup_PreservesBookedSlotId()
    {
        var slotId = Guid.NewGuid();
        var client = new Mock<BookingGrpc.BookingGrpcClient>();
        client.Setup(x => x.CheckActiveBookingForCheckInAsync(It.IsAny<CheckActiveBookingRequest>(),
                It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new CheckActiveBookingResponse
            {
                HasActiveBooking = true, ReservationId = Guid.NewGuid().ToString(), SlotId = slotId.ToString(), TotalAmount = 50000
            }));
        var lookup = new PrepaidBookingGrpcLookup(client.Object, NullLogger<PrepaidBookingGrpcLookup>.Instance);

        var result = await lookup.FindAsync("51A-12345", Guid.NewGuid(), DateTime.UtcNow);

        result!.SlotId.Should().Be(slotId);
    }

    /// <summary>Parking occupancy conflicts retain the Session conflict pattern.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_AlreadyExists_ThrowsSlotConflict()
    {
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(x => x.OccupySlotAsync(It.IsAny<OccupySlotRequest>(), It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.AlreadyExists, "occupied")));
        var gateway = new ParkingLotGrpcGateway(client.Object, NullLogger<ParkingLotGrpcGateway>.Instance);

        var act = () => gateway.OccupySlotAsync(Guid.NewGuid(), "Z", "51A-12345", Guid.NewGuid());

        await act.Should().ThrowAsync<SlotOccupiedException>();
    }

    /// <summary>Reassignment uses hold release rather than the checkout path which preserves reservations.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ReleaseHold_UsesOriginalSlotAndReservation()
    {
        var slotId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(x => x.ReleaseSlotHoldAsync(It.Is<ReleaseSlotHoldRequest>(r =>
                r.SlotId == slotId.ToString() && r.ReservationId == reservationId.ToString()),
                It.IsAny<Metadata>(), It.Is<DateTime?>(d => d > DateTime.UtcNow), It.IsAny<CancellationToken>()))
            .Returns(Call(new ReleaseSlotHoldResponse { Success = true }));
        var gateway = new ParkingLotGrpcGateway(client.Object, NullLogger<ParkingLotGrpcGateway>.Instance);

        (await gateway.ReleaseSlotHoldAsync(slotId, reservationId)).Should().BeTrue();
        client.VerifyAll();
    }

    /// <summary>
    /// Verifies that GetParkingLotNameAsync returns the trimmed lot name when found via gRPC.
    /// </summary>
    [Fact]
    public async Task GetParkingLotName_WhenFound_ReturnsTrimmedName()
    {
        var lotId = Guid.NewGuid();
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(x => x.GetParkingLotByIdAsync(
                It.Is<GetParkingLotByIdRequest>(r => r.ParkingLotId == lotId.ToString()),
                It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(new GetParkingLotByIdResponse { ParkingLotId = lotId.ToString(), Name = "  Bãi xe nhiều tầng A  " }));
        var gateway = new ParkingLotGrpcGateway(client.Object, NullLogger<ParkingLotGrpcGateway>.Instance);

        var name = await gateway.GetParkingLotNameAsync(lotId);

        name.Should().Be("Bãi xe nhiều tầng A");
    }

    /// <summary>
    /// Verifies that GetParkingLotNameAsync returns null when the parking lot is not found via gRPC.
    /// </summary>
    [Fact]
    public async Task GetParkingLotName_WhenNotFound_ReturnsNull()
    {
        var lotId = Guid.NewGuid();
        var client = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        client.Setup(x => x.GetParkingLotByIdAsync(
                It.IsAny<GetParkingLotByIdRequest>(),
                It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.NotFound, "not found")));
        var gateway = new ParkingLotGrpcGateway(client.Object, NullLogger<ParkingLotGrpcGateway>.Instance);

        var name = await gateway.GetParkingLotNameAsync(lotId);

        name.Should().BeNull();
    }

    /// <summary>Wraps a response in a completed gRPC call.</summary>
    /// <typeparam name="T">Response type.</typeparam>
    /// <param name="response">Response value.</param>
    /// <returns>The completed call.</returns>
    private static AsyncUnaryCall<T> Call<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });
}
