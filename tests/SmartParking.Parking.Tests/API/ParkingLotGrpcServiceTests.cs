using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Shared.Contracts.Seed;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Security;

namespace SmartParking.Parking.Tests.API;

public class ParkingLotGrpcServiceTests
{
    /// <summary>The occupied slot supplies its lot even when the caller omitted a lot identifier.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_WithoutLot_ReturnsActualSlotsLot()
    {
        var lotId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A-01", 1, 0, 0, 0, 0);
        _senderMock.Setup(x => x.Send(It.IsAny<PrepareOccupySlotQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepareOccupySlotResult(true, null, slot.SlotCode, PricingTerms.Default, DynamicPricingDecision.Standard));
        _senderMock.Setup(x => x.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlotDto.From(slot));

        var result = await _service.OccupySlot(new OccupySlotRequest
        {
            SlotCode = slot.SlotCode, LicensePlate = "51A-12345", SessionId = Guid.NewGuid().ToString()
        }, new TestServerCallContext());

        result.ParkingLotId.Should().Be(lotId.ToString());
    }

    /// <summary>Concurrent occupation reaches Session as an AlreadyExists RPC failure.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OccupySlot_WhenOccupied_ReportsGrpcConflict()
    {
        var lot = ParkingLot.Create("LOT-01", "Lot", "Address", 100);
        _lotRepoMock.Setup(x => x.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _senderMock.Setup(x => x.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SmartParking.Parking.Application.Common.Exceptions.ConflictException("occupied", "SLOT_OCCUPIED"));

        var act = () => _service.OccupySlot(new OccupySlotRequest
        {
            ParkingLotId = lot.Id.ToString(), SlotCode = "A-01", LicensePlate = "51A-12345", SessionId = Guid.NewGuid().ToString()
        }, new TestServerCallContext());

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.AlreadyExists);
    }

    private readonly Mock<IParkingLotRepository> _lotRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<ILotPricingRepository> _pricingRepoMock = new();
    private readonly Mock<IStaffAssignmentRepository> _staffAssignmentRepoMock = new();
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IHubContext<ParkingHub, IParkingHubClient>> _hubContextMock = new();
    private readonly Mock<IHubClients<IParkingHubClient>> _hubClientsMock = new();
    private readonly Mock<IParkingHubClient> _clientProxyMock = new();
    private readonly Mock<ILogger<ParkingLotGrpcService>> _loggerMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private readonly ParkingLotGrpcService _service;

    public ParkingLotGrpcServiceTests()
    {
        _hubContextMock.Setup(h => h.Clients).Returns(_hubClientsMock.Object);
        _hubClientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(_clientProxyMock.Object);
        _hubClientsMock.Setup(c => c.All).Returns(_clientProxyMock.Object);

        WireGrpcHandlers(
            _senderMock,
            _lotRepoMock.Object,
            _slotRepoMock.Object,
            _pricingRepoMock.Object,
            _staffAssignmentRepoMock.Object,
            _unitOfWorkMock.Object);

        _service = new ParkingLotGrpcService(
            _senderMock.Object,
            _loggerMock.Object);
    }

    internal static void WireGrpcHandlers(
        Mock<ISender> senderMock,
        IParkingLotRepository lotRepo,
        IParkingSlotRepository slotRepo,
        ILotPricingRepository pricingRepo,
        IStaffAssignmentRepository staffAssignmentRepo,
        IUnitOfWork? unitOfWork = null)
    {
        var getLotSummary = new GetParkingLotSummaryForGrpcHandler(lotRepo, slotRepo);
        var checkAvail = new CheckSlotAvailabilityForGrpcHandler(lotRepo, slotRepo, pricingRepo);
        var prepareOccupy = new PrepareOccupySlotHandler(lotRepo, slotRepo, pricingRepo, Mock.Of<ILogger<PrepareOccupySlotHandler>>());
        var getPricing = new GetLotPricingForGrpcHandler(lotRepo, pricingRepo);
        var checkStaff = new CheckStaffLotAssignmentForGrpcHandler(lotRepo, staffAssignmentRepo);
        var getStaff = new GetActiveStaffAssignmentsForGrpcHandler(staffAssignmentRepo);
        var getBookable = new GetBookableSlotForGrpcHandler(slotRepo, lotRepo);
        var getSlotsOfLot = new GetSlotsOfLotForGrpcHandler(lotRepo, slotRepo);
        var holdSlot = new HoldSlotCommandHandler(slotRepo, unitOfWork);
        var releaseHold = new ReleaseSlotHoldCommandHandler(slotRepo, unitOfWork);

        senderMock.Setup(s => s.Send(It.IsAny<GetParkingLotSummaryForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetParkingLotSummaryForGrpcQuery q, CancellationToken ct) => getLotSummary.Handle(q, ct));
        senderMock.Setup(s => s.Send(It.IsAny<CheckSlotAvailabilityForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((CheckSlotAvailabilityForGrpcQuery q, CancellationToken ct) => checkAvail.Handle(q, ct));
        senderMock.Setup(s => s.Send(It.IsAny<PrepareOccupySlotQuery>(), It.IsAny<CancellationToken>()))
            .Returns((PrepareOccupySlotQuery q, CancellationToken ct) => prepareOccupy.Handle(q, ct));
        senderMock.Setup(s => s.Send(It.IsAny<GetLotPricingForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetLotPricingForGrpcQuery q, CancellationToken ct) => getPricing.Handle(q, ct));
        senderMock.Setup(s => s.Send(It.IsAny<CheckStaffLotAssignmentForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((CheckStaffLotAssignmentForGrpcQuery q, CancellationToken ct) => checkStaff.Handle(q, ct));
        senderMock.Setup(s => s.Send(It.IsAny<GetActiveStaffAssignmentsForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetActiveStaffAssignmentsForGrpcQuery q, CancellationToken ct) => getStaff.Handle(q, ct));
        senderMock.Setup(s => s.Send(It.IsAny<GetBookableSlotForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetBookableSlotForGrpcQuery q, CancellationToken ct) => getBookable.Handle(q, ct));
        senderMock.Setup(s => s.Send(It.IsAny<GetSlotsOfLotForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetSlotsOfLotForGrpcQuery q, CancellationToken ct) => getSlotsOfLot.Handle(q, ct));
        senderMock.Setup(s => s.Send(It.IsAny<HoldSlotCommand>(), It.IsAny<CancellationToken>()))
            .Returns((HoldSlotCommand c, CancellationToken ct) => holdSlot.Handle(c, ct));
        senderMock.Setup(s => s.Send(It.IsAny<ReleaseSlotHoldCommand>(), It.IsAny<CancellationToken>()))
            .Returns((ReleaseSlotHoldCommand c, CancellationToken ct) => releaseHold.Handle(c, ct));
    }

    #region CheckStaffLotAssignment Tests

    [Fact]
    public async Task CheckStaffLotAssignment_WhenInvalidStaffId_ReturnsFalse()
    {
        var request = new CheckStaffLotAssignmentRequest
        {
            StaffUserId = "invalid-guid",
            ParkingLotId = Guid.NewGuid().ToString()
        };
        var context = new TestServerCallContext();

        var response = await _service.CheckStaffLotAssignment(request, context);

        Assert.False(response.IsAssigned);
        Assert.Equal(ParkingLotMessages.StaffIdInvalid, response.Message);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenLotNotFound_ReturnsFalse()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();

        _lotRepoMock.Setup(r => r.GetByIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);
        _lotRepoMock.Setup(r => r.GetSummaryAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var request = new CheckStaffLotAssignmentRequest
        {
            StaffUserId = staffId.ToString(),
            ParkingLotId = lotId.ToString()
        };
        var context = new TestServerCallContext();

        var response = await _service.CheckStaffLotAssignment(request, context);

        Assert.False(response.IsAssigned);
        Assert.Equal(ParkingLotMessages.LotNotFound, response.Message);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenAssigned_ReturnsTrue()
    {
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

        var response = await _service.CheckStaffLotAssignment(request, context);

        Assert.True(response.IsAssigned);
        Assert.Equal("Bãi xe Trung tâm", response.LotName);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenNotAssigned_ReturnsFalse()
    {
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

        var response = await _service.CheckStaffLotAssignment(request, context);

        Assert.False(response.IsAssigned);
        Assert.Contains("chưa được phân công", response.Message);
    }

    #endregion

    #region GetActiveStaffAssignments Tests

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

    #endregion

    #region GetParkingLotById Tests

    [Fact]
    public async Task GetParkingLotById_WhenFound_ReturnsDetails()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.CountByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(100);
        _slotRepoMock.Setup(r => r.GetCountByStatusAsync(lot.Id, SlotStatus.Available, It.IsAny<CancellationToken>()))
            .ReturnsAsync(45);

        var request = new GetParkingLotByIdRequest { ParkingLotId = lot.Id.ToString() };
        var context = new TestServerCallContext();

        var response = await _service.GetParkingLotById(request, context);

        Assert.Equal(lot.Id.ToString(), response.ParkingLotId);
        Assert.Equal("Bãi xe Trung tâm", response.Name);
        Assert.Equal(100, response.TotalSlots);
        Assert.Equal(45, response.AvailableSlots);
        Assert.True(response.IsActive);
    }

    [Fact]
    public async Task GetParkingLotById_WhenNotFound_ThrowsRpcException()
    {
        var lotId = Guid.NewGuid();
        _lotRepoMock.Setup(r => r.GetByIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);
        _lotRepoMock.Setup(r => r.GetSummaryAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var request = new GetParkingLotByIdRequest { ParkingLotId = lotId.ToString() };
        var context = new TestServerCallContext();

        var ex = await Assert.ThrowsAsync<RpcException>(() => _service.GetParkingLotById(request, context));
        Assert.Equal(StatusCode.NotFound, ex.StatusCode);
    }

    #endregion

    #region CheckSlotAvailability Tests

    [Fact]
    public async Task CheckSlotAvailability_WhenLotNotFound_ReturnsNotAvailable()
    {
        var lotId = Guid.NewGuid();
        _lotRepoMock.Setup(r => r.GetByIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);
        _lotRepoMock.Setup(r => r.GetSummaryAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var request = new CheckSlotAvailabilityRequest { ParkingLotId = lotId.ToString() };
        var context = new TestServerCallContext();

        var response = await _service.CheckSlotAvailability(request, context);

        Assert.False(response.IsAvailable);
    }

    [Fact]
    public async Task CheckSlotAvailability_WhenPreferredSlotAvailable_ReturnsPreferredSlot()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot1 = ParkingSlot.Create(lot.Id, floorId, zoneId, "A-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);
        var slot2 = ParkingSlot.Create(lot.Id, floorId, zoneId, "A-02", 2, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetSlotsByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot> { slot1, slot2 });

        var policy = LotPricingPolicy.CreateDefault(lot.Id, DateTime.UtcNow, null);
        _pricingRepoMock.Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(policy);

        var request = new CheckSlotAvailabilityRequest
        {
            ParkingLotId = lot.Id.ToString(),
            PreferredSlotCode = "A-02"
        };
        var context = new TestServerCallContext();

        var response = await _service.CheckSlotAvailability(request, context);

        Assert.True(response.IsAvailable);
        Assert.Equal("A-02", response.SlotNumber);
        Assert.Equal(policy.Terms.HourlyPrice, response.HourlyPriceVnd);
    }

    [Fact]
    public async Task CheckSlotAvailability_WhenPreferredSlotOccupied_FallsBackToOtherAvailable()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot1 = ParkingSlot.Create(lot.Id, floorId, zoneId, "A-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);
        var slot2 = ParkingSlot.Create(lot.Id, floorId, zoneId, "A-02", 2, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetSlotsByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot> { slot1, slot2 });

        var policy = LotPricingPolicy.CreateDefault(lot.Id, DateTime.UtcNow, null);
        _pricingRepoMock.Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(policy);

        var request = new CheckSlotAvailabilityRequest
        {
            ParkingLotId = lot.Id.ToString(),
            PreferredSlotCode = "A-02"
        };
        var context = new TestServerCallContext();

        var response = await _service.CheckSlotAvailability(request, context);

        Assert.True(response.IsAvailable);
        Assert.Equal("A-01", response.SlotNumber);
    }

    [Fact]
    public async Task CheckSlotAvailability_WhenNoSlotsAvailable_ReturnsFalse()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot1 = ParkingSlot.Create(lot.Id, floorId, zoneId, "A-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetSlotsByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot> { slot1 });

        var request = new CheckSlotAvailabilityRequest
        {
            ParkingLotId = lot.Id.ToString(),
            PreferredSlotCode = "A-01"
        };
        var context = new TestServerCallContext();

        var response = await _service.CheckSlotAvailability(request, context);

        Assert.False(response.IsAvailable);
    }

    #endregion

    #region ReserveSlot Tests

    [Fact]
    public async Task ReserveSlot_WhenSuccess_ReturnsTrue()
    {
        var slotId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A-05", 5, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Reserved);
        var dto = ParkingSlotDto.From(slot);

        var notifier = new SignalRLotStatusChangedNotifier(_hubContextMock.Object);
        _senderMock.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .Returns<UpdateSlotStatusCommand, CancellationToken>(async (_, ct) =>
            {
                await notifier.NotifySlotStatusChangedAsync(dto, ct);
                return dto;
            });

        var request = new ReserveSlotRequest
        {
            SlotId = slotId.ToString(),
            BookingId = bookingId.ToString()
        };
        var context = new TestServerCallContext();

        var response = await _service.ReserveSlot(request, context);

        Assert.True(response.Success);
        Assert.Contains("A-05", response.Message);
        _clientProxyMock.Verify(c => c.SlotStatusChanged(dto), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ReserveSlot_WhenExceptionThrown_ReturnsFalse()
    {
        _senderMock.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Slot cannot be reserved."));

        var request = new ReserveSlotRequest
        {
            SlotId = Guid.NewGuid().ToString(),
            BookingId = Guid.NewGuid().ToString()
        };
        var context = new TestServerCallContext();

        var response = await _service.ReserveSlot(request, context);

        Assert.False(response.Success);
        Assert.Contains("Slot cannot be reserved", response.Message);
    }

    #endregion

    #region OccupySlot Tests

    [Fact]
    public async Task OccupySlot_WithExplicitSlotCode_OccupiesAndReturnsPricing()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lot.Id, floorId, zoneId, "B-03", 3, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied);
        var dto = ParkingSlotDto.From(slot);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _senderMock.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var policy = LotPricingPolicy.CreateDefault(lot.Id, DateTime.UtcNow, null);
        _pricingRepoMock.Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(policy);

        var request = new OccupySlotRequest
        {
            ParkingLotId = lot.Id.ToString(),
            SessionId = Guid.NewGuid().ToString(),
            LicensePlate = "51F-123.45",
            SlotCode = "B-03"
        };
        var context = new TestServerCallContext();

        var response = await _service.OccupySlot(request, context);

        Assert.True(response.Success);
        Assert.Equal("B-03", response.SlotCode);
        Assert.Equal(policy.Terms.HourlyPrice, response.HourlyPriceVnd);
    }

    [Fact]
    public async Task OccupySlot_WhenSlotCodeEmpty_FindsAvailableSlot()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lot.Id, floorId, zoneId, "B-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);
        var dto = ParkingSlotDto.From(slot);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetSlotsByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot> { slot });
        _senderMock.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var request = new OccupySlotRequest
        {
            ParkingLotId = lot.Id.ToString(),
            SessionId = Guid.NewGuid().ToString(),
            LicensePlate = "51F-123.45",
            SlotCode = ""
        };
        var context = new TestServerCallContext();

        var response = await _service.OccupySlot(request, context);

        Assert.True(response.Success);
        Assert.Equal("B-01", response.SlotCode);
    }

    [Fact]
    public async Task OccupySlot_WhenNoSlotAvailable_ReturnsFalse()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetSlotsByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot>());

        var request = new OccupySlotRequest
        {
            ParkingLotId = lot.Id.ToString(),
            SessionId = Guid.NewGuid().ToString(),
            LicensePlate = "51F-123.45",
            SlotCode = ""
        };
        var context = new TestServerCallContext();

        var response = await _service.OccupySlot(request, context);

        Assert.False(response.Success);
        Assert.Contains("Không tìm thấy ô đỗ trống", response.Message);
    }

    [Fact]
    public async Task OccupySlot_WhenExceptionThrown_ReturnsFalse()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Trung tâm", "123 Đường A", 100);
        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _senderMock.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Failed to occupy slot."));

        var request = new OccupySlotRequest
        {
            ParkingLotId = lot.Id.ToString(),
            SessionId = Guid.NewGuid().ToString(),
            LicensePlate = "51F-123.45",
            SlotCode = "A-01"
        };
        var context = new TestServerCallContext();

        var response = await _service.OccupySlot(request, context);

        Assert.False(response.Success);
        Assert.Contains("Failed to occupy slot", response.Message);
    }

    #endregion

    #region ReleaseSlot Tests

    [Fact]
    public async Task ReleaseSlot_WithSlotId_ReleasesSuccessfully()
    {
        var slotId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A-01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);
        var dto = ParkingSlotDto.From(slot);

        var notifier = new SignalRLotStatusChangedNotifier(_hubContextMock.Object);
        _senderMock.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .Returns<UpdateSlotStatusCommand, CancellationToken>(async (_, ct) =>
            {
                await notifier.NotifySlotStatusChangedAsync(dto, ct);
                return dto;
            });

        var request = new ReleaseSlotRequest
        {
            SlotId = slotId.ToString(),
            ParkingLotId = lotId.ToString(),
            BookingId = "BK-001"
        };
        var context = new TestServerCallContext();

        var response = await _service.ReleaseSlot(request, context);

        Assert.True(response.Success);
        Assert.Contains("A-01", response.Message);
        _clientProxyMock.Verify(c => c.SlotStatusChanged(dto), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ReleaseSlot_WhenExceptionThrown_ReturnsFalse()
    {
        _senderMock.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Slot not found."));

        var request = new ReleaseSlotRequest
        {
            SlotCode = "A-01",
            BookingId = "BK-001"
        };
        var context = new TestServerCallContext();

        var response = await _service.ReleaseSlot(request, context);

        Assert.False(response.Success);
        Assert.Contains("Slot not found", response.Message);
    }

    #endregion

    #region ResolveLotAsync Tests (via CheckStaffLotAssignment)

    [Fact]
    public async Task CheckStaffLotAssignment_WhenLotCodeProvided_ResolvesByCode()
    {
        var staffId = Guid.NewGuid();
        var lot = ParkingLot.Create("LOT-CENTRAL", "Bãi xe Trung tâm", "123 Đường A", 100);
        var assignment = StaffAssignment.Create(staffId, lot.Id);

        _lotRepoMock.Setup(r => r.GetByCodeAsync("LOT-CENTRAL", It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _staffAssignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        var request = new CheckStaffLotAssignmentRequest
        {
            StaffUserId = staffId.ToString(),
            ParkingLotId = "LOT-CENTRAL"
        };
        var context = new TestServerCallContext();

        var response = await _service.CheckStaffLotAssignment(request, context);

        Assert.True(response.IsAssigned);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenLotIdEmpty_ResolvesDefaultLot()
    {
        var staffId = Guid.NewGuid();
        var defaultLot = ParkingLot.Create("LOT-DEFAULT", "Bãi xe Mặc định", "123 Đường A", 100);
        var assignment = StaffAssignment.Create(staffId, defaultLot.Id);

        _lotRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingLot> { defaultLot });
        _staffAssignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        var request = new CheckStaffLotAssignmentRequest
        {
            StaffUserId = staffId.ToString(),
            ParkingLotId = ""
        };
        var context = new TestServerCallContext();

        var response = await _service.CheckStaffLotAssignment(request, context);

        Assert.True(response.IsAssigned);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenLotFoundBySummaryFallback_ResolvesLot()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Summary", "123 Đường A", 100);
        var assignment = StaffAssignment.Create(staffId, lot.Id);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);
        _lotRepoMock.Setup(r => r.GetSummaryAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _staffAssignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        var request = new CheckStaffLotAssignmentRequest
        {
            StaffUserId = staffId.ToString(),
            ParkingLotId = lotId.ToString()
        };
        var context = new TestServerCallContext();

        var response = await _service.CheckStaffLotAssignment(request, context);

        Assert.True(response.IsAssigned);
    }

    [Fact]
    public async Task OccupySlot_WhenNoSlotCodeAndNoAvailableSlot_ReturnsFail()
    {
        var lot = ParkingLot.Create("LOT-01", "Bãi xe Khu A", "123 Đường A", 100);
        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetSlotsByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot>());

        var request = new OccupySlotRequest
        {
            ParkingLotId = lot.Id.ToString(),
            SlotCode = "",
            LicensePlate = "51K-882.99",
            SessionId = Guid.NewGuid().ToString()
        };

        var response = await _service.OccupySlot(request, new TestServerCallContext());

        Assert.False(response.Success);
        Assert.Contains("Không tìm thấy ô đỗ trống", response.Message);
    }

    [Fact]
    public async Task ReserveSlot_WhenExceptionThrown_ReturnsFail()
    {
        _senderMock
            .Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Slot is locked"));

        var request = new ReserveSlotRequest
        {
            SlotId = Guid.NewGuid().ToString(),
            BookingId = "BOOK-123"
        };

        var response = await _service.ReserveSlot(request, new TestServerCallContext());

        Assert.False(response.Success);
        Assert.Contains("Slot is locked", response.Message);
    }

    [Fact]
    public async Task GetBookableSlot_WhenSlotNotFound_ReturnsNotFound()
    {
        var slotId = Guid.NewGuid();
        _slotRepoMock.Setup(r => r.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSlot?)null);

        var request = new GetBookableSlotRequest
        {
            SlotId = slotId.ToString(),
            ParkingLotId = Guid.NewGuid().ToString()
        };

        var response = await _service.GetBookableSlot(request, new TestServerCallContext());

        Assert.False(response.Found);
        Assert.False(response.IsBookable);
    }

    [Fact]
    public async Task GetBookableSlot_WhenSlotAvailable_ReturnsBookable()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);
        _lotRepoMock.Setup(r => r.GetByIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingLot.Create("L01", "Lot 1", "Address 1", 100));

        var request = new GetBookableSlotRequest
        {
            SlotId = slot.Id.ToString(),
            ParkingLotId = lotId.ToString()
        };

        var response = await _service.GetBookableSlot(request, new TestServerCallContext());

        Assert.True(response.Found);
        Assert.True(response.IsBookable);
        Assert.Equal("A01", response.SlotCode);
    }

    [Fact]
    public async Task HoldSlot_WhenSlotAvailable_MarksReservedAndReturnsSuccess()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);
        var userId = Guid.NewGuid();

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var request = new SmartParking.Shared.Grpc.ParkingLot.HoldSlotRequest
        {
            SlotId = slot.Id.ToString(),
            ReservationId = Guid.NewGuid().ToString(),
            UserId = userId.ToString(),
            PlateNumber = "51F-12345",
            ReservedUntilUnixSeconds = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds()
        };

        var response = await _service.HoldSlot(request, new TestServerCallContext());

        Assert.True(response.Success);
        Assert.Equal(SlotStatus.Reserved, slot.Status);
        Assert.Equal(userId, slot.ReservedByUserId);
        _slotRepoMock.Verify(r => r.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HoldSlot_WhenSameUserExtendsActiveHold_UpdatesReservedUntilAndReturnsSuccess()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);
        slot.MarkAsReserved(userId, "51F-12345", DateTime.UtcNow.AddMinutes(15));

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var extendedUntil = DateTimeOffset.UtcNow.AddHours(3);
        var request = new SmartParking.Shared.Grpc.ParkingLot.HoldSlotRequest
        {
            SlotId = slot.Id.ToString(),
            ReservationId = Guid.NewGuid().ToString(),
            UserId = userId.ToString(),
            PlateNumber = "51F-12345",
            ReservedUntilUnixSeconds = extendedUntil.ToUnixTimeSeconds()
        };

        var response = await _service.HoldSlot(request, new TestServerCallContext());

        Assert.True(response.Success);
        Assert.Equal(SlotStatus.Reserved, slot.Status);
        Assert.Equal(userId, slot.ReservedByUserId);
        Assert.True(slot.ReservedUntil >= extendedUntil.UtcDateTime.AddSeconds(-2));
        _slotRepoMock.Verify(r => r.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReleaseSlotHold_WhenSlotReserved_MarksAvailableAndReturnsSuccess()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Reserved);

        _slotRepoMock.Setup(r => r.GetByIdAsync(slot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var request = new ReleaseSlotHoldRequest
        {
            SlotId = slot.Id.ToString(),
            ReservationId = Guid.NewGuid().ToString()
        };

        var response = await _service.ReleaseSlotHold(request, new TestServerCallContext());

        Assert.True(response.Success);
        Assert.Equal(SlotStatus.Available, slot.Status);
        _slotRepoMock.Verify(r => r.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region Demo Shift Bypass Tests

    [Fact]
    public async Task CheckStaffLotAssignmentHandler_WhenOffShiftAndSkipShiftCheck_AllowsAssignedStaff()
    {
        var staffId = Guid.NewGuid();
        var lot = ParkingLot.Create("LOT-DEMO", "Bãi Demo", "123 Đường A", 50);
        var assignment = StaffAssignment.Create(staffId, lot.Id);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _staffAssignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment> { assignment });

        var workforceMock = new Mock<IWorkforceGateway>();
        workforceMock.Setup(w => w.IsStaffOnShiftAsync(staffId, lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var handler = new CheckStaffLotAssignmentForGrpcHandler(_lotRepoMock.Object, _staffAssignmentRepoMock.Object, workforceMock.Object);

        var normalResult = await handler.Handle(new CheckStaffLotAssignmentForGrpcQuery(staffId, lot.Id.ToString(), SkipShiftCheck: false), CancellationToken.None);
        var demoResult = await handler.Handle(new CheckStaffLotAssignmentForGrpcQuery(staffId, lot.Id.ToString(), SkipShiftCheck: true), CancellationToken.None);

        Assert.False(normalResult.IsAssigned);
        Assert.True(demoResult.IsAssigned);
        workforceMock.Verify(w => w.IsStaffOnShiftAsync(staffId, lot.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckStaffLotAssignmentHandler_WhenNotAssignedToLotAndSkipShiftCheck_StillDenies()
    {
        var staffId = Guid.NewGuid();
        var lot = ParkingLot.Create("LOT-OTHER", "Bãi Khác", "456 Đường B", 50);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _staffAssignmentRepoMock.Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<StaffAssignment>());

        var workforceMock = new Mock<IWorkforceGateway>();
        var handler = new CheckStaffLotAssignmentForGrpcHandler(_lotRepoMock.Object, _staffAssignmentRepoMock.Object, workforceMock.Object);

        var result = await handler.Handle(new CheckStaffLotAssignmentForGrpcQuery(staffId, lot.Id.ToString(), SkipShiftCheck: true), CancellationToken.None);

        Assert.False(result.IsAssigned);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenDemoMetadataInDevelopment_ForwardsSkipShiftCheckTrue()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var configMock = new Mock<IConfiguration>();
        configMock.Setup(c => c[DemoAccounts.EnabledKey]).Returns((string?)null);
        var envMock = new Mock<IHostEnvironment>();
        envMock.SetupGet(e => e.EnvironmentName).Returns(Environments.Development);

        var senderMock = new Mock<ISender>();
        senderMock.Setup(s => s.Send(It.IsAny<CheckStaffLotAssignmentForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckStaffLotAssignmentGrpcResult(true, "OK", "Bãi Demo"));

        var service = new ParkingLotGrpcService(senderMock.Object, _loggerMock.Object, null, configMock.Object, envMock.Object);
        var context = new TestServerCallContext();
        context.RequestHeaders.Add(DemoShiftBypassContext.GrpcMetadataKey, "true");

        var response = await service.CheckStaffLotAssignment(
            new CheckStaffLotAssignmentRequest { StaffUserId = staffId.ToString(), ParkingLotId = lotId.ToString() },
            context);

        Assert.True(response.IsAssigned);
        senderMock.Verify(
            s => s.Send(
                It.Is<CheckStaffLotAssignmentForGrpcQuery>(q => q.StaffUserId == staffId && q.SkipShiftCheck),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CheckStaffLotAssignment_WhenDemoMetadataInProductionDisabled_IgnoresSkipShiftCheck()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var configMock = new Mock<IConfiguration>();
        configMock.Setup(c => c[DemoAccounts.EnabledKey]).Returns((string?)null);
        var envMock = new Mock<IHostEnvironment>();
        envMock.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var senderMock = new Mock<ISender>();
        senderMock.Setup(s => s.Send(It.IsAny<CheckStaffLotAssignmentForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckStaffLotAssignmentGrpcResult(false, "Off shift", "Bãi Prod"));

        var service = new ParkingLotGrpcService(senderMock.Object, _loggerMock.Object, null, configMock.Object, envMock.Object);
        var context = new TestServerCallContext();
        context.RequestHeaders.Add(DemoShiftBypassContext.GrpcMetadataKey, "true");

        var response = await service.CheckStaffLotAssignment(
            new CheckStaffLotAssignmentRequest { StaffUserId = staffId.ToString(), ParkingLotId = lotId.ToString() },
            context);

        Assert.False(response.IsAssigned);
        senderMock.Verify(
            s => s.Send(
                It.Is<CheckStaffLotAssignmentForGrpcQuery>(q => q.StaffUserId == staffId && !q.SkipShiftCheck),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    #endregion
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
