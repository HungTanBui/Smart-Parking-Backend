using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class StaffAssignmentGrpcGatewayTests
{
    private readonly Mock<ParkingLotGrpc.ParkingLotGrpcClient> _clientMock = new();

    private static AsyncUnaryCall<GetActiveStaffAssignmentsResponse> Call(GetActiveStaffAssignmentsResponse response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    private void SetupResponse(GetActiveStaffAssignmentsResponse response) =>
        _clientMock
            .Setup(c => c.GetActiveStaffAssignmentsAsync(
                It.IsAny<GetActiveStaffAssignmentsRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(response));

    [Fact]
    public async Task GetActiveAssignmentsForStaffAsync_ShouldReturnEveryAssignmentWithLotManager()
    {
        var staffId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var response = new GetActiveStaffAssignmentsResponse();
        response.Assignments.Add(new StaffAssignmentInfo
        {
            AssignmentId = Guid.NewGuid().ToString(), StaffUserId = staffId.ToString(), ParkingLotId = Guid.NewGuid().ToString(),
            LotName = "A", LotCode = "A", AssignedFrom = DateTimeOffset.UtcNow.ToString("O"), LotManagerUserId = managerId.ToString()
        });
        response.Assignments.Add(new StaffAssignmentInfo
        {
            AssignmentId = Guid.NewGuid().ToString(), StaffUserId = staffId.ToString(), ParkingLotId = Guid.NewGuid().ToString(),
            LotName = "B", LotCode = "B", AssignedFrom = DateTimeOffset.UtcNow.ToString("O"), LotManagerUserId = ""
        });
        response.Assignments.Add(new StaffAssignmentInfo
        {
            AssignmentId = Guid.NewGuid().ToString(), StaffUserId = Guid.NewGuid().ToString(), ParkingLotId = Guid.NewGuid().ToString(),
            LotName = "C", LotCode = "C", AssignedFrom = "", LotManagerUserId = managerId.ToString()
        });
        SetupResponse(response);
        var gateway = new StaffAssignmentGrpcGateway(NullLogger<StaffAssignmentGrpcGateway>.Instance, _clientMock.Object);

        var result = await gateway.GetActiveAssignmentsForStaffAsync(staffId);

        result.Should().HaveCount(2);
        result.Select(a => a.LotManagerUserId).Should().BeEquivalentTo(new Guid?[] { managerId, null });
    }

    [Fact]
    public async Task GetActiveAssignmentsForStaffAsync_WhenRpcFails_ShouldThrowServiceUnavailable()
    {
        _clientMock
            .Setup(c => c.GetActiveStaffAssignmentsAsync(
                It.IsAny<GetActiveStaffAssignmentsRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "down")));
        var gateway = new StaffAssignmentGrpcGateway(NullLogger<StaffAssignmentGrpcGateway>.Instance, _clientMock.Object);

        Func<Task> act = () => gateway.GetActiveAssignmentsForStaffAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public async Task GetActiveAssignmentsForStaffAsync_WhenClientMissing_ShouldThrowServiceUnavailable()
    {
        var gateway = new StaffAssignmentGrpcGateway(NullLogger<StaffAssignmentGrpcGateway>.Instance);

        Func<Task> act = () => gateway.GetActiveAssignmentsForStaffAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }
}
