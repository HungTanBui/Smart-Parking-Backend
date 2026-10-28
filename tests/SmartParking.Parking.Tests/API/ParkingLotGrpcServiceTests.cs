using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Grpc.ParkingLot;
using Xunit;

namespace SmartParking.Parking.Tests.API;

public class ParkingLotGrpcServiceTests
{
    private readonly Mock<IParkingLotRepository> _lotRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<ILotPricingRepository> _pricingRepoMock = new();
    private readonly Mock<IStaffAssignmentRepository> _staffAssignmentRepoMock = new();
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IHubContext<ParkingHub, IParkingHubClient>> _hubContextMock = new();
    private readonly Mock<ILogger<ParkingLotGrpcService>> _loggerMock = new();

    private readonly ParkingLotGrpcService _service;

    public ParkingLotGrpcServiceTests()
    {
        _service = new ParkingLotGrpcService(
            _lotRepoMock.Object,
            _slotRepoMock.Object,
            _pricingRepoMock.Object,
            _staffAssignmentRepoMock.Object,
            _senderMock.Object,
            _hubContextMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenAssigned_ReturnsTrue()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        var assignment = StaffAssignment.Create(staffId, lot.Id);
        assignment.SetParkingLot(lot);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _staffAssignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        var request = new CheckStaffLotAssignmentRequest
        {
            StaffUserId = staffId.ToString(),
            ParkingLotId = lot.Id.ToString()
        };

        var context = new TestServerCallContext();

        // Act
        var response = await _service.CheckStaffLotAssignment(request, context);

        // Assert
        Assert.True(response.IsAssigned);
        Assert.Equal("Bãi xe Trung tâm", response.LotName);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenNotAssigned_ReturnsFalse()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var lot1 = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        var otherLot = ParkingLot.Create("LOT-02", "Bãi xe Khu B", "456 Đường B", 100);
        var assignmentForOtherLot = StaffAssignment.Create(staffId, otherLot.Id);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot1.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot1);
        _staffAssignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignmentForOtherLot });

        var request = new CheckStaffLotAssignmentRequest
        {
            StaffUserId = staffId.ToString(),
            ParkingLotId = lot1.Id.ToString()
        };

        var context = new TestServerCallContext();

        // Act
        var response = await _service.CheckStaffLotAssignment(request, context);

        // Assert
        Assert.False(response.IsAssigned);
        Assert.Contains("not assigned", response.Message);
    }

    [Fact]
    public async Task GetActiveStaffAssignments_ReturnsMappedAssignments()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        var assignment = StaffAssignment.Create(staffId, lot.Id);
        assignment.SetParkingLot(lot);

        _staffAssignmentRepoMock.Setup(r => r.GetAllAssignmentsAsync(null, null, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        var request = new GetActiveStaffAssignmentsRequest();
        var context = new TestServerCallContext();

        // Act
        var response = await _service.GetActiveStaffAssignments(request, context);

        // Assert
        Assert.Single(response.Assignments);
        Assert.Equal(staffId.ToString(), response.Assignments[0].StaffUserId);
        Assert.Equal("Bãi xe Trung tâm", response.Assignments[0].LotName);
        Assert.Equal("LOT-01", response.Assignments[0].LotCode);
    }
}

public class TestServerCallContext : ServerCallContext
{
    private readonly Metadata _requestHeaders = new();
    private readonly CancellationToken _cancellationToken = CancellationToken.None;

    protected override string MethodCore => "TestMethod";
    protected override string HostCore => "localhost";
    protected override string PeerCore => "127.0.0.1";
    protected override DateTime DeadlineCore => DateTime.MaxValue;
    protected override Metadata RequestHeadersCore => _requestHeaders;
    protected override CancellationToken CancellationTokenCore => _cancellationToken;
    protected override Metadata ResponseTrailersCore => new();
    protected override Status StatusCore { get; set; }
    protected override WriteOptions? WriteOptionsCore { get; set; }
    protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());

    protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => null!;
    protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
}
