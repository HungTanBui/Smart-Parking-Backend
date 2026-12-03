using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingStructure.Slots;
using SmartParking.Parking.Application.Features.Pricing;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Parking.Tests.API;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Parking.Tests.Application;

public class PricingAndSlotsBranchTests
{
    private readonly Mock<IParkingLotRepository> _lotRepoMock = new();
    private readonly Mock<IParkingFloorRepository> _floorRepoMock = new();
    private readonly Mock<IParkingZoneRepository> _zoneRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<ILotPricingRepository> _pricingRepoMock = new();
    private readonly Mock<IStaffAssignmentRepository> _staffAssignmentRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    [Fact]
    public async Task GetEffectivePricingHandler_CoversLocalDateTime_NotFound_AndNullCurrentPolicy()
    {
        var lot = ParkingLot.Create("LOT-P1", "Bãi xe 1", "Địa chỉ", 100);
        _lotRepoMock.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        var handler = new GetEffectivePricingHandler(_lotRepoMock.Object, _pricingRepoMock.Object);

        // 1. Not found branch (L41)
        _pricingRepoMock.Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new GetEffectivePricingQuery(lot.Id, DateTime.Now), CancellationToken.None));

        // 2. Local DateTime & current policy null vs non-null (L40, L46)
        var policy = LotPricingPolicy.Create(lot.Id, 1, DateTime.UtcNow.AddDays(1), Guid.NewGuid(), PricingTerms.Default);
        _pricingRepoMock.SetupSequence(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(policy)
            .ReturnsAsync((LotPricingPolicy?)null);

        var dto = await handler.Handle(new GetEffectivePricingQuery(lot.Id, DateTime.Now, CallerIsAdmin: true), CancellationToken.None);
        dto.Should().NotBeNull();
    }

    [Fact]
    public async Task GetPricingHistoryHandler_WhenOnlyFutureVersions_CoversNullCurrentBranch()
    {
        var lot = ParkingLot.Create("LOT-P2", "Bãi xe 2", "Địa chỉ", 100);
        _lotRepoMock.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        var futurePolicy = LotPricingPolicy.Create(lot.Id, 1, DateTime.UtcNow.AddDays(5), Guid.NewGuid(), PricingTerms.Default);
        _pricingRepoMock.Setup(r => r.GetByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LotPricingPolicy> { futurePolicy });

        var handler = new GetPricingHistoryHandler(_lotRepoMock.Object, _pricingRepoMock.Object);
        var list = await handler.Handle(new GetPricingHistoryQuery(lot.Id), CancellationToken.None);
        list.Should().HaveCount(1);
    }

    /// <summary>
    /// Covers ToUtc for every DateTimeKind and the handler fallbacks (current values kept, no current tariff).
    /// </summary>
    [Fact]
    public async Task UpdatePricingValidatorAndHandler_CoversToUtcAndFallbackBranches()
    {
        // ToUtc branches (Utc, Local, Unspecified)
        var utcTime = new DateTime(2026, 10, 28, 10, 0, 0, DateTimeKind.Utc);
        var localTime = new DateTime(2026, 10, 28, 10, 0, 0, DateTimeKind.Local);
        var unspecTime = new DateTime(2026, 10, 28, 10, 0, 0, DateTimeKind.Unspecified);

        UpdatePricingCommandValidator.ToUtc(utcTime).Kind.Should().Be(DateTimeKind.Utc);
        UpdatePricingCommandValidator.ToUtc(localTime).Kind.Should().Be(DateTimeKind.Utc);
        UpdatePricingCommandValidator.ToUtc(unspecTime).Kind.Should().Be(DateTimeKind.Utc);

        var lot = ParkingLot.Create("LOT-P3", "Bãi xe 3", "Địa chỉ", 100);
        _lotRepoMock.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _lotRepoMock.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        var existingPolicy = LotPricingPolicy.Create(lot.Id, 1, DateTime.UtcNow.AddDays(-1), Guid.NewGuid(), PricingTerms.Default);
        _pricingRepoMock.SetupSequence(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingPolicy) // tariff in force now (fallback)
            .ReturnsAsync(existingPolicy) // tariff in force at EffectiveFrom (unchanged check)
            .ReturnsAsync((LotPricingPolicy?)null);

        var handler = new UpdatePricingHandler(_lotRepoMock.Object, _pricingRepoMock.Object, _unitOfWorkMock.Object);

        // Request with slightly past EffectiveFrom (within tolerance: requested < now) and all optional fields null
        var cmdFallback = new UpdatePricingCommand(
            LotId: lot.Id,
            AdminId: Guid.NewGuid(),
            EffectiveFrom: DateTime.UtcNow.AddSeconds(-5),
            GraceMinutes: null,
            RoundingMinutes: null,
            FirstBlockMinutes: null,
            FirstBlockPrice: null,
            HourlyPrice: 20_000,
            ExtendedBlockMinutes: null,
            ExtendedBlockPrice: null,
            OvernightFee: null,
            OvernightStart: null,
            OvernightEnd: null,
            MonthlyFee: null,
            MaxDynamicMultiplier: null);

        var res1 = await handler.Handle(cmdFallback, CancellationToken.None);
        res1.HourlyPrice.Should().Be(20_000);

        // Request with future EffectiveFrom (requested >= now), null currentPolicy, and all optional fields populated
        _pricingRepoMock.Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        var cmdExplicit = new UpdatePricingCommand(
            LotId: lot.Id,
            AdminId: Guid.NewGuid(),
            EffectiveFrom: DateTime.UtcNow.AddHours(2),
            GraceMinutes: 10,
            RoundingMinutes: 30,
            FirstBlockMinutes: 60,
            FirstBlockPrice: 15_000,
            HourlyPrice: 25_000,
            ExtendedBlockMinutes: 120,
            ExtendedBlockPrice: 40_000,
            OvernightFee: 50_000,
            OvernightStart: "22:00",
            OvernightEnd: "06:00",
            MonthlyFee: 1_500_000,
            MaxDynamicMultiplier: 1.2m);

        var res2 = await handler.Handle(cmdExplicit, CancellationToken.None);
        res2.GraceMinutes.Should().Be(10);
    }

    [Fact]
    public async Task SlotUseCases_CoversZoneNotFound_OverflowConflicts_BatchUpdate_AndSaveFloorLayoutBranches()
    {
        var lot = ParkingLot.Create("LOT-S1", "Bãi xe S1", "Địa chỉ", 100);
        _lotRepoMock.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);
        _lotRepoMock.Setup(r => r.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lot);

        // 1. SlotQueriesHandler ZoneNotFound (L37)
        var slotQueries = new SlotQueriesHandler(_lotRepoMock.Object, _zoneRepoMock.Object, _slotRepoMock.Object);
        await Assert.ThrowsAsync<NotFoundException>(() =>
            slotQueries.Handle(new GetZoneSlotsQuery(lot.Id, Guid.NewGuid(), true), CancellationToken.None));

        // 2. BulkCreateSlotsHandler ZoneNotFound (L101) & > 5 conflicts (L122)
        var bulkHandler = new BulkCreateSlotsHandler(_lotRepoMock.Object, _floorRepoMock.Object, _zoneRepoMock.Object, _slotRepoMock.Object, _unitOfWorkMock.Object);
        await Assert.ThrowsAsync<NotFoundException>(() =>
            bulkHandler.Handle(new BulkCreateSlotsCommand(lot.Id, Guid.NewGuid(), Guid.NewGuid(), 2, 1, null), CancellationToken.None));

        var floor = ParkingFloor.Create(lot.Id, 1, "Tầng 1", "T1", "1", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Khu A");
        typeof(ParkingZone).GetProperty("Floor")!.SetValue(zone, floor);
        _zoneRepoMock.Setup(r => r.GetAsync(lot.Id, zone.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(zone);
        _slotRepoMock.Setup(r => r.GetCodesIncludingDeletedAsync(lot.Id, "1-A", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { "1-A01", "1-A02", "1-A03", "1-A04", "1-A05", "1-A06" });

        var conflictEx = await Assert.ThrowsAsync<ConflictException>(() =>
            bulkHandler.Handle(new BulkCreateSlotsCommand(lot.Id, zone.Id, Guid.NewGuid(), 6, 1, "EV"), CancellationToken.None));
        conflictEx.Message.Should().Contain("…");

        // 3. BatchUpdateSlotsValidator & BatchUpdateSlotsHandler branches (L254, L258, L299, L305, L311, L359)
        var batchValidator = new BatchUpdateSlotsCommandValidator();
        (await batchValidator.ValidateAsync(new BatchUpdateSlotsCommand(lot.Id, Guid.NewGuid(), null, "EV", null))).IsValid.Should().BeFalse();
        (await batchValidator.ValidateAsync(new BatchUpdateSlotsCommand(lot.Id, Guid.NewGuid(), new[] { Guid.NewGuid() }, null, null))).IsValid.Should().BeFalse();

        var batchHandler = new BatchUpdateSlotsHandler(_lotRepoMock.Object, _floorRepoMock.Object, _slotRepoMock.Object, _unitOfWorkMock.Object);
        var slot1 = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "1-A01", 1, 0, 0, 0, 0, SlotType.Standard);
        _slotRepoMock.Setup(r => r.GetByIdsInLotAsync(lot.Id, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot>());

        await Assert.ThrowsAsync<NotFoundException>(() =>
            batchHandler.Handle(new BatchUpdateSlotsCommand(lot.Id, Guid.NewGuid(), new[] { slot1.Id }, "EV", null), CancellationToken.None));

        _slotRepoMock.Setup(r => r.GetByIdsInLotAsync(lot.Id, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot> { slot1 });

        var batchRes = await batchHandler.Handle(new BatchUpdateSlotsCommand(lot.Id, Guid.NewGuid(), new[] { slot1.Id }, "EV", null), CancellationToken.None);
        batchRes.UpdatedCount.Should().Be(1);

        // 4. SaveFloorLayoutHandler branches (L437, L443, L445, L450)
        var layoutHandler = new SaveFloorLayoutHandler(_lotRepoMock.Object, _floorRepoMock.Object, _slotRepoMock.Object, _unitOfWorkMock.Object);
        await Assert.ThrowsAsync<NotFoundException>(() =>
            layoutHandler.Handle(new SaveFloorLayoutCommand(lot.Id, Guid.NewGuid(), Guid.NewGuid(), null), CancellationToken.None));

        _floorRepoMock.Setup(r => r.GetAsync(lot.Id, floor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(floor);
        _slotRepoMock.Setup(r => r.GetTrackedByFloorInLotAsync(lot.Id, floor.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot> { slot1 });

        var layoutResNull = await layoutHandler.Handle(new SaveFloorLayoutCommand(lot.Id, floor.Id, Guid.NewGuid(), null), CancellationToken.None);
        layoutResNull.SyncedSlotCount.Should().Be(0);

        var items = new[]
        {
            new FloorSlotLayoutItemInput(Guid.NewGuid(), "EV", true, 1, 1, "H", 2.5f, 5f, 1f, 0f, 1f, 0f),
            new FloorSlotLayoutItemInput(slot1.Id, null, null, 1, 2, "H", 2.5f, 5f, 2f, 0f, 2f, 0f)
        };
        var layoutResItems = await layoutHandler.Handle(new SaveFloorLayoutCommand(lot.Id, floor.Id, Guid.NewGuid(), items), CancellationToken.None);
        layoutResItems.SyncedSlotCount.Should().Be(1);
    }

    [Fact]
    public async Task ParkingLotGrpcService_CoversRemainingPreferredSlotFloorAndNullLotOccupyBranches()
    {
        var senderMock = new Mock<ISender>();
        var hubContextMock = new Mock<IHubContext<ParkingHub, IParkingHubClient>>();
        var hubClientsMock = new Mock<IHubClients<IParkingHubClient>>();
        var clientProxyMock = new Mock<IParkingHubClient>();
        hubContextMock.Setup(h => h.Clients).Returns(hubClientsMock.Object);
        hubClientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(clientProxyMock.Object);
        hubClientsMock.Setup(c => c.All).Returns(clientProxyMock.Object);

        ParkingLotGrpcServiceTests.WireGrpcHandlers(
            senderMock,
            _lotRepoMock.Object,
            _slotRepoMock.Object,
            _pricingRepoMock.Object,
            _staffAssignmentRepoMock.Object);

        var service = new ParkingLotGrpcService(
            senderMock.Object,
            NullLogger<ParkingLotGrpcService>.Instance);

        var lot = ParkingLot.Create("LOT-G1", "Bãi G1", "Địa chỉ", 50);
        var floor = ParkingFloor.Create(lot.Id, 2, "Tầng 2", "T2", "2", 3.5f);
        var slotOccupied = ParkingSlot.Create(lot.Id, floor.Id, Guid.NewGuid(), "2-A01", 1, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Occupied);
        var slotAvailWithFloor = ParkingSlot.Create(lot.Id, floor.Id, Guid.NewGuid(), "2-A02", 2, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Available);
        typeof(ParkingSlot).GetProperty("Floor")!.SetValue(slotAvailWithFloor, floor);

        _lotRepoMock.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slotRepoMock.Setup(r => r.GetSlotsByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSlot> { slotOccupied, slotAvailWithFloor });

        // PreferredSlotCode matches occupied slot -> falls back to available slot with Floor != null (covers L88 & L116)
        var checkResp = await service.CheckSlotAvailability(new CheckSlotAvailabilityRequest
        {
            ParkingLotId = lot.Id.ToString(),
            PreferredSlotCode = "2-A01"
        }, new TestServerCallContext());

        checkResp.IsAvailable.Should().BeTrue();
        checkResp.Floor.Should().Be(2);

        // OccupySlot when ResolveLotAsync returns null (lot == null) and SlotCode is provided -> covers L183, L185, L212, L318!
        _lotRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<ParkingLot>());
        senderMock.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlotDto.From(slotAvailWithFloor));

        var occupyResp = await service.OccupySlot(new OccupySlotRequest
        {
            ParkingLotId = "",
            SlotCode = "2-A02",
            LicensePlate = "51K-999.99",
            SessionId = Guid.NewGuid().ToString()
        }, new TestServerCallContext());

        occupyResp.Success.Should().BeTrue();
    }
}

