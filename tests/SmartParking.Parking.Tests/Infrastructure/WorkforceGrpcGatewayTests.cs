using Grpc.Core;
using SmartParking.Parking.Infrastructure.Workforce;
using SmartParking.Shared.Grpc.Workforce;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Parking asks Workforce to drop a staff member's unstarted shifts when they leave a lot.
/// </summary>
public class WorkforceGrpcGatewayTests
{
    /// <summary>
    /// The staff member and the lot are sent as strings and the number of removed shifts comes back.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task ReleaseStaffFromLot_SendsTheIdsAndReturnsTheRemovedShifts()
    {
        var staff = Guid.NewGuid();
        var lot = Guid.NewGuid();
        ReleaseStaffFromLotRequest? sent = null;
        using var cts = new CancellationTokenSource();
        var client = new Mock<WorkforceGrpc.WorkforceGrpcClient>();
        client.Setup(c => c.ReleaseStaffFromLotAsync(It.IsAny<ReleaseStaffFromLotRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), cts.Token))
            .Callback((ReleaseStaffFromLotRequest r, Metadata _, DateTime? _, CancellationToken _) => sent = r)
            .Returns(new AsyncUnaryCall<ReleaseStaffFromLotResponse>(Task.FromResult(new ReleaseStaffFromLotResponse { RemovedShifts = 3 }),
                Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));

        var removed = await new WorkforceGrpcGateway(client.Object).ReleaseStaffFromLotAsync(staff, lot, cts.Token);

        removed.Should().Be(3);
        sent!.StaffUserId.Should().Be(staff.ToString());
        sent.ParkingLotId.Should().Be(lot.ToString());
    }
}
