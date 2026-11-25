using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Common.Security;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Infrastructure.GrpcClients;

namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// How Workforce reads lots and lot staff from Parking (gRPC mapping and failures) and the lot access rules built on it.
/// </summary>
public class ParkingLotGatewayAndLotAccessTests
{
    private readonly Mock<ParkingLotGrpc.ParkingLotGrpcClient> _client = new();

    private ParkingLotGrpcGateway Gateway() => new(_client.Object, NullLogger<ParkingLotGrpcGateway>.Instance);

    /// <summary>
    /// A finished gRPC call returning the response.
    /// </summary>
    /// <typeparam name="T">Response type.</typeparam>
    /// <param name="response">The response.</param>
    /// <returns>The call.</returns>
    private static AsyncUnaryCall<T> Ok<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    /// <summary>
    /// A gRPC call failing with the status code.
    /// </summary>
    /// <typeparam name="T">Response type.</typeparam>
    /// <param name="code">The status code.</param>
    /// <returns>The call.</returns>
    private static AsyncUnaryCall<T> Fails<T>(StatusCode code) =>
        new(Task.FromException<T>(new RpcException(new Status(code, "test"))), Task.FromResult(new Metadata()),
            () => new Status(code, "test"), () => new Metadata(), () => { });

    private void LotReturns(AsyncUnaryCall<GetParkingLotByIdResponse> call) =>
        _client.Setup(x => x.GetParkingLotByIdAsync(It.IsAny<GetParkingLotByIdRequest>(), It.IsAny<Metadata>(),
            It.IsAny<DateTime?>(), It.IsAny<CancellationToken>())).Returns(call);

    private void LotStaffReturns(AsyncUnaryCall<GetActiveStaffAssignmentsResponse> call) =>
        _client.Setup(x => x.ListLotStaffAssignmentsAsync(It.IsAny<ListLotStaffAssignmentsRequest>(), It.IsAny<Metadata>(),
            It.IsAny<DateTime?>(), It.IsAny<CancellationToken>())).Returns(call);

    private void StaffReturns(AsyncUnaryCall<GetActiveStaffAssignmentsResponse> call) =>
        _client.Setup(x => x.GetActiveStaffAssignmentsAsync(It.IsAny<GetActiveStaffAssignmentsRequest>(), It.IsAny<Metadata>(),
            It.IsAny<DateTime?>(), It.IsAny<CancellationToken>())).Returns(call);

    private static StaffAssignmentInfo Info(Guid staffId, Guid lotId, string assignedFrom = "2026-10-01T01:00:00Z") =>
        new()
        {
            AssignmentId = Guid.NewGuid().ToString(),
            StaffUserId = staffId.ToString(),
            ParkingLotId = lotId.ToString(),
            AssignedFrom = assignedFrom
        };

    [Fact]
    public async Task GetSummary_MapsTheLot_WithEntranceAndManager()
    {
        var lotId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        LotReturns(Ok(new GetParkingLotByIdResponse
        {
            ParkingLotId = lotId.ToString(), Code = "lot-a", Name = "Bãi A", IsActive = true, ManagerUserId = managerId.ToString(),
            Latitude = 10.5, Longitude = 106.25, HasEntrance = true, EntranceLatitude = 10.75, EntranceLongitude = 106.5
        }));

        var lot = await Gateway().GetSummaryAsync(lotId);

        lot.Should().Be(new LotInfo(lotId, "lot-a", "Bãi A", true, managerId, 10.5m, 106.25m, 10.75m, 106.5m));
    }

    [Fact]
    public async Task GetSummary_WithoutEntranceOrManager_LeavesThemNull()
    {
        var lotId = Guid.NewGuid();
        LotReturns(Ok(new GetParkingLotByIdResponse { ParkingLotId = lotId.ToString(), Code = "lot-b", Name = "Bãi B" }));

        var lot = await Gateway().GetSummaryAsync(lotId);

        lot!.ManagerId.Should().BeNull();
        lot.EntranceLatitude.Should().BeNull();
        lot.EntranceLongitude.Should().BeNull();
        lot.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task GetSummary_UnknownLot_IsNull()
    {
        LotReturns(Fails<GetParkingLotByIdResponse>(StatusCode.NotFound));

        (await Gateway().GetSummaryAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task EveryCall_WhenParkingIsDown_IsServiceUnavailable()
    {
        LotReturns(Fails<GetParkingLotByIdResponse>(StatusCode.Unavailable));
        LotStaffReturns(Fails<GetActiveStaffAssignmentsResponse>(StatusCode.Unavailable));
        StaffReturns(Fails<GetActiveStaffAssignmentsResponse>(StatusCode.DeadlineExceeded));
        var gateway = Gateway();

        foreach (var call in new Func<Task>[]
                 {
                     () => gateway.GetSummaryAsync(Guid.NewGuid()),
                     () => gateway.GetActiveAssignmentsByLotIdAsync(Guid.NewGuid()),
                     () => gateway.GetActiveByStaffIdAsync(Guid.NewGuid())
                 })
        {
            (await call.Should().ThrowAsync<ServiceUnavailableException>()).Which.Message.Should().Be(ShiftMessages.ParkingUnavailable);
        }
    }

    [Fact]
    public async Task GetActiveAssignmentsByLot_MapsEveryAssignment()
    {
        var lotId = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var response = new GetActiveStaffAssignmentsResponse();
        response.Assignments.Add(Info(a, lotId));
        response.Assignments.Add(Info(b, lotId));
        LotStaffReturns(Ok(response));

        var list = await Gateway().GetActiveAssignmentsByLotIdAsync(lotId);

        list.Select(x => x.StaffUserId).Should().Equal(a, b);
        list.Should().OnlyContain(x => x.ParkingLotId == lotId);
        list[0].AssignedFrom.Should().Be(new DateTimeOffset(2026, 10, 1, 1, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task GetActiveByStaff_PicksThatPersonsAssignment_AndReadsABadDateAsMinValue()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var response = new GetActiveStaffAssignmentsResponse();
        response.Assignments.Add(Info(Guid.NewGuid(), Guid.NewGuid()));
        response.Assignments.Add(Info(staffId, lotId, "not-a-date"));
        StaffReturns(Ok(response));

        var found = await Gateway().GetActiveByStaffIdAsync(staffId);

        found!.ParkingLotId.Should().Be(lotId);
        found.AssignedFrom.Should().Be(DateTimeOffset.MinValue);
    }

    [Fact]
    public async Task GetActiveByStaff_NotOnDutyAnywhere_IsNull()
    {
        StaffReturns(Ok(new GetActiveStaffAssignmentsResponse()));

        (await Gateway().GetActiveByStaffIdAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task IsManagedBy_OnlyForTheLotsOwner()
    {
        var lots = new FakeParkingLotGateway();
        var owner = Guid.NewGuid();
        var owned = lots.AddLot(owner);
        var unmanaged = lots.AddLot(null);
        var access = new LotAccess(lots);

        (await access.IsManagedByAsync(owned.Id, owner, default)).Should().BeTrue();
        (await access.IsManagedByAsync(owned.Id, Guid.NewGuid(), default)).Should().BeFalse();
        (await access.IsManagedByAsync(unmanaged.Id, owner, default)).Should().BeFalse();
        (await access.IsManagedByAsync(Guid.NewGuid(), owner, default)).Should().BeFalse();
    }

    [Fact]
    public async Task IsOnDuty_OnlyAtTheLotThePersonWorksAt()
    {
        var lots = new FakeParkingLotGateway();
        var here = lots.AddLot(null);
        var there = lots.AddLot(null);
        var staff = Guid.NewGuid();
        lots.PutStaff(staff, here.Id);
        var access = new LotAccess(lots);

        (await access.IsOnDutyAsync(staff, here.Id, default)).Should().BeTrue();
        (await access.IsOnDutyAsync(staff, there.Id, default)).Should().BeFalse();
        (await access.IsOnDutyAsync(Guid.NewGuid(), here.Id, default)).Should().BeFalse();
    }
}
