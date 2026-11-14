using Grpc.Core;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Grpc.ParkingLot;
using Xunit;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// The parts of Parking's gRPC API that the Workforce service reads: the lot code and coordinates of
/// GetParkingLotById, and the staff on duty at one lot (ListLotStaffAssignments).
/// </summary>
public class WorkforceGrpcEndpointsTests
{
    private readonly Mock<ISender> _sender = new();
    private readonly Mock<IStaffAssignmentRepository> _assignments = new();
    private readonly Mock<IParkingLotRepository> _lots = new();

    private ParkingLotGrpcService Service() => new(_sender.Object, NullLogger<ParkingLotGrpcService>.Instance);

    /// <summary>
    /// Routes the list query to the real handler backed by the repository mocks.
    /// </summary>
    private void WireListHandler()
    {
        var handler = new ListLotStaffAssignmentsForGrpcHandler(_assignments.Object, _lots.Object);
        _sender.Setup(s => s.Send(It.IsAny<ListLotStaffAssignmentsForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((ListLotStaffAssignmentsForGrpcQuery q, CancellationToken ct) => handler.Handle(q, ct));
    }

    [Fact]
    public async Task GetParkingLotById_SendsCodeCoordinatesAndEntrance()
    {
        var lotId = Guid.NewGuid();
        var manager = Guid.NewGuid();
        _sender.Setup(s => s.Send(It.IsAny<GetParkingLotSummaryForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ParkingLotSummaryGrpcDto(lotId, "Bãi A", "1 Lê Lợi", 10, 4, true, manager, "lot-a",
                10.5m, 106.25m, 10.75m, 106.5m));

        var r = await Service().GetParkingLotById(new GetParkingLotByIdRequest { ParkingLotId = lotId.ToString() }, new TestServerCallContext());

        r.Code.Should().Be("lot-a");
        r.ManagerUserId.Should().Be(manager.ToString());
        (r.Latitude, r.Longitude).Should().Be((10.5, 106.25));
        r.HasEntrance.Should().BeTrue();
        (r.EntranceLatitude, r.EntranceLongitude).Should().Be((10.75, 106.5));
    }

    [Fact]
    public async Task GetParkingLotById_WithoutEntranceOrManager_SaysSo()
    {
        var lotId = Guid.NewGuid();
        _sender.Setup(s => s.Send(It.IsAny<GetParkingLotSummaryForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ParkingLotSummaryGrpcDto(lotId, "Bãi B", "2 Lê Lợi", 10, 4, true, null, "lot-b",
                10.5m, 106.25m, 10.75m, null));

        var r = await Service().GetParkingLotById(new GetParkingLotByIdRequest { ParkingLotId = lotId.ToString() }, new TestServerCallContext());

        r.ManagerUserId.Should().BeEmpty();
        r.HasEntrance.Should().BeFalse();
    }

    [Fact]
    public async Task ListLotStaffAssignments_ReturnsTheStaffOnDutyAtThatLot()
    {
        WireListHandler();
        var lot = ParkingLot.Create("LOT-W", "Bãi Workforce", "3 Lê Lợi", 2);
        var manager = Guid.NewGuid();
        lot.AssignManager(manager, Guid.NewGuid());
        var a = StaffAssignment.Create(Guid.NewGuid(), lot.Id, manager);
        var b = StaffAssignment.Create(Guid.NewGuid(), lot.Id, manager);
        _lots.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _assignments.Setup(r => r.GetActiveAssignmentsByLotIdAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync([a, b]);

        var r = await Service().ListLotStaffAssignments(
            new ListLotStaffAssignmentsRequest { ParkingLotId = lot.Id.ToString() }, new TestServerCallContext());

        r.Assignments.Select(x => x.StaffUserId).Should().Equal(a.StaffUserId.ToString(), b.StaffUserId.ToString());
        r.Assignments.Should().OnlyContain(x =>
            x.ParkingLotId == lot.Id.ToString() && x.LotCode == "LOT-W" && x.LotName == "Bãi Workforce" &&
            x.LotManagerUserId == manager.ToString());
    }

    [Fact]
    public async Task ListLotStaffAssignments_UnknownLot_IsEmpty()
    {
        WireListHandler();
        var lotId = Guid.NewGuid();
        _lots.Setup(r => r.GetSummaryAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync((ParkingLot?)null);

        var r = await Service().ListLotStaffAssignments(
            new ListLotStaffAssignmentsRequest { ParkingLotId = lotId.ToString() }, new TestServerCallContext());

        r.Assignments.Should().BeEmpty();
        _assignments.Verify(x => x.GetActiveAssignmentsByLotIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListLotStaffAssignments_WithABadLotId_IsInvalidArgument()
    {
        var act = () => Service().ListLotStaffAssignments(
            new ListLotStaffAssignmentsRequest { ParkingLotId = "not-a-guid" }, new TestServerCallContext());

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
        _sender.Verify(s => s.Send(It.IsAny<ListLotStaffAssignmentsForGrpcQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
