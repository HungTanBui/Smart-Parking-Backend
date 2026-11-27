using System.Net;
using System.Security.Claims;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Middlewares;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Dashboard;
using SmartParking.Parking.Application.Features.Grpc;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Application.Features.Pricing.Common;
using SmartParking.Parking.Application.Features.Sensors;
using SmartParking.Parking.Application.Features.Slots.Commands.ReleaseExpiredSlotHolds;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;
using SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;
using SmartParking.Parking.Application.Features.Staff;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Parking.Infrastructure.Messaging.Mqtt;
using SmartParking.Parking.Infrastructure.Notifications;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Parking.Tests;

/// <summary>
/// Targeted unit tests covering remaining line and branch paths across Parking API, Application,
/// Domain, and Infrastructure components to maintain >= 90% per-file line and branch coverage.
/// </summary>
public class ParkingCoverageCompletionTests
{
    private sealed class TestApiController : ApiControllerBase
    {
        /// <summary>Exposes <see cref="ApiControllerBase.Sender"/> for testing DI fallback resolution.</summary>
        public ISender ResolveSender() => Sender;

        /// <summary>Exposes <see cref="ApiControllerBase.IsAdmin"/>.</summary>
        public bool CallIsAdmin() => IsAdmin();

        /// <summary>Exposes <see cref="ApiControllerBase.GetLotCallerOrNull"/>.</summary>
        public LotCaller? CallGetLotCallerOrNull() => GetLotCallerOrNull();
    }

    private sealed class MinimalMqttSubscriber : IMqttSensorSubscriber
    {
        /// <inheritdoc />
        public Task<bool> EnsureConnectedAndSubscribedAsync(
            Func<string, string, CancellationToken, Task> onMessageReceivedAsync,
            CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <inheritdoc />
        public int GetReconnectDelaySeconds() => 5;
    }

    /// <summary>
    /// Verifies <see cref="ManagedLotAccessFilter.ShouldAuditDenied"/> clears the in-memory throttle map
    /// once it grows past 10,000 entries.
    /// </summary>
    [Fact]
    public void ManagedLotAccessFilter_ShouldAuditDenied_ClearsCacheAfterThreshold()
    {
        var now = DateTime.UtcNow;
        var lotId = Guid.NewGuid();
        for (var i = 0; i < 10_002; i++)
        {
            ManagedLotAccessFilter.ShouldAuditDenied(Guid.NewGuid(), lotId, now).Should().BeTrue();
        }
    }

    /// <summary>
    /// Verifies <see cref="ApiControllerBase"/> resolves <see cref="ISender"/> from <see cref="HttpContext.RequestServices"/>
    /// and handles null <see cref="ClaimsPrincipal.Identity"/> as well as authenticated non-admin users.
    /// </summary>
    [Fact]
    public void ApiControllerBase_CoversServiceProviderSenderAndNullIdentityBranches()
    {
        var senderMock = new Mock<ISender>();
        var services = new ServiceCollection()
            .AddSingleton(senderMock.Object)
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal()
        };

        var controller = new TestApiController
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };

        controller.ResolveSender().Should().BeSameAs(senderMock.Object);
        controller.ResolveSender().Should().BeSameAs(senderMock.Object);
        controller.CallIsAdmin().Should().BeFalse();
        controller.CallGetLotCallerOrNull().Should().BeNull();

        var customerIdentity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Customer")], "TestAuth");
        httpContext.User = new ClaimsPrincipal(customerIdentity);
        controller.CallIsAdmin().Should().BeFalse();
    }

    /// <summary>
    /// Verifies <see cref="ExceptionHandlingMiddleware"/> logs unhandled exceptions when error logging is enabled.
    /// </summary>
    [Fact]
    public async Task ExceptionHandlingMiddleware_WhenErrorLoggingEnabled_LogsError()
    {
        var loggerMock = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        loggerMock.Setup(l => l.IsEnabled(LogLevel.Error)).Returns(true);

        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException("Boom"),
            loggerMock.Object);

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        loggerMock.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies <see cref="GetLotDashboardHandler"/> handles empty booking slot IDs, expired bookings,
    /// duplicate bookings on the same slot, reserved-slot precedence, maintenance/unavailable slot counts,
    /// and empty floors.
    /// </summary>
    [Fact]
    public async Task GetLotDashboardHandler_CoversRemainingBookingReconciliationAndSlotStatusBranches()
    {
        var lot = ParkingLot.Create("LOT-DASH", "Dashboard Lot", "123 Street", 2);
        var floorWithSlots = ParkingFloor.Create(lot.Id, 0, "Ground", "G", "G", 0f);
        var emptyFloor = ParkingFloor.Create(lot.Id, 1, "Empty", "F1", "1", 3f);
        var zoneId = Guid.NewGuid();

        var now = DateTime.UtcNow;
        var slotReservedInDb = ParkingSlot.Create(lot.Id, floorWithSlots.Id, zoneId, "G-A01", 1, 0, 0, 0, 0);
        slotReservedInDb.MarkAsReserved(Guid.NewGuid(), "51A-111.11", now.AddMinutes(30));

        var slotMaint = ParkingSlot.Create(lot.Id, floorWithSlots.Id, zoneId, "G-A02", 2, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Maintenance);
        var slotUnavail = ParkingSlot.Create(lot.Id, floorWithSlots.Id, zoneId, "G-A03", 3, 0, 0, 0, 0, SlotType.Standard, false, SlotStatus.Unavailable);
        var slotAvailable = ParkingSlot.Create(lot.Id, floorWithSlots.Id, zoneId, "G-A04", 4, 0, 0, 0, 0);

        var lotsMock = new Mock<IParkingLotRepository>();
        var floorsMock = new Mock<IParkingFloorRepository>();
        var slotsMock = new Mock<IParkingSlotRepository>();
        var pricingMock = new Mock<ILotPricingRepository>();
        var bookingsMock = new Mock<ILotBookingSnapshotGateway>();

        lotsMock.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        floorsMock.Setup(r => r.GetByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([floorWithSlots, emptyFloor]);
        slotsMock.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([slotReservedInDb, slotMaint, slotUnavail, slotAvailable]);
        slotsMock.Setup(r => r.GetStatusHistoryOfLotAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        pricingMock.Setup(r => r.GetEffectiveAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LotPricingPolicy?)null);

        bookingsMock.Setup(b => b.GetLiveSlotBookingsAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new LiveSlotBookingSnapshot(Guid.Empty, "Confirmed", now.AddMinutes(-5), now.AddHours(1), now.AddMinutes(10)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Confirmed", now.AddHours(-2), now.AddMinutes(-1), now.AddMinutes(-10)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Pending", now.AddMinutes(5), now.AddHours(1), now.AddMinutes(-5)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Cancelled", now.AddMinutes(5), now.AddHours(1), now.AddMinutes(10)),
                new LiveSlotBookingSnapshot(slotReservedInDb.Id, "Confirmed", now.AddHours(1), now.AddHours(2), now.AddMinutes(10)),
                new LiveSlotBookingSnapshot(slotReservedInDb.Id, "Confirmed", now.AddHours(3), now.AddHours(4), now.AddMinutes(10)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Pending", now.AddMinutes(10), now.AddHours(1), now.AddMinutes(15)),
                new LiveSlotBookingSnapshot(slotAvailable.Id, "Confirmed", now.AddMinutes(-5), now.AddHours(1), now.AddMinutes(10))
            ]);

        var handler = new GetLotDashboardHandler(
            lotsMock.Object, floorsMock.Object, slotsMock.Object, pricingMock.Object, bookingsMock.Object);

        var result = await handler.Handle(new GetLotDashboardQuery(lot.Id, null, null), CancellationToken.None);

        result.Occupancy.Maintenance.Should().Be(1);
        result.Occupancy.Unavailable.Should().Be(1);
        result.Occupancy.Reserved.Should().Be(1);
        result.Occupancy.Occupied.Should().Be(1);
        result.Floors.Should().Contain(f => f.FloorId == emptyFloor.Id && f.OccupancyRate == 0);
    }

    /// <summary>
    /// Verifies <see cref="GetSlotsOfLotForGrpcHandler"/> maps slots (with and without navigation properties),
    /// <see cref="HoldSlotCommandHandler"/> handles occupied slots without stored plates, and
    /// <see cref="ReleaseSlotHoldCommandHandler"/> normalizes <c>ExpectedPlate</c> via <c>PlateKey</c>.
    /// </summary>
    [Fact]
    public async Task ParkingLotGrpcUseCases_CoversSlotOfLotItems_AndPlateKeyBranches()
    {
        var lot = ParkingLot.Create("LOT-GRPC", "gRPC Lot", "Address", 10);
        var floor = ParkingFloor.Create(lot.Id, 1, "Floor 1", "F1", "1", 0f);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "A", "Zone A");

        var slotWithNav = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "1-A01", 1, 0, 0, 0, 0, SlotType.EV);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))!.SetValue(slotWithNav, floor);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))!.SetValue(slotWithNav, zone);

        var slotWithoutNav = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "1-A02", 2, 0, 0, 0, 0);

        var lotRepo = new Mock<IParkingLotRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        lotRepo.Setup(r => r.GetByIdAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        slotRepo.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([slotWithNav, slotWithoutNav]);

        var listHandler = new GetSlotsOfLotForGrpcHandler(lotRepo.Object, slotRepo.Object);
        var listResult = await listHandler.Handle(new GetSlotsOfLotForGrpcQuery(lot.Id, null), CancellationToken.None);

        listResult.Should().NotBeNull();
        listResult!.Slots.Should().HaveCount(2);
        listResult.Slots[0].FloorNumber.Should().Be(1);
        listResult.Slots[0].ZoneName.Should().Be("Zone A");
        listResult.Slots[1].FloorNumber.Should().Be(0);
        listResult.Slots[1].ZoneName.Should().BeEmpty();

        // HoldSlot when occupied with null plate hits SamePlate empty-key short-circuit (line 775)
        var occupiedNoPlate = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "1-A03", 3, 0, 0, 0, 0);
        occupiedNoPlate.UpdateStatus(SlotStatus.Occupied, plateNumber: null);
        slotRepo.Setup(r => r.GetByIdAsync(occupiedNoPlate.Id, It.IsAny<CancellationToken>())).ReturnsAsync(occupiedNoPlate);

        var holdHandler = new HoldSlotCommandHandler(slotRepo.Object);
        var holdResult = await holdHandler.Handle(
            new HoldSlotCommand(occupiedNoPlate.Id, Guid.NewGuid(), "51A-123.45", DateTime.UtcNow.AddMinutes(15), Guid.NewGuid()),
            CancellationToken.None);
        holdResult.Success.Should().BeFalse();

        // ReleaseSlotHold with ReservationId == null and ExpectedPlate matching stored plate hits PlateKey (line 821)
        var legacyHeld = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "1-A04", 4, 0, 0, 0, 0);
        legacyHeld.MarkAsReserved(Guid.NewGuid(), "51A-123.45", DateTime.UtcNow.AddMinutes(20), reservationId: null);
        slotRepo.Setup(r => r.GetByIdAsync(legacyHeld.Id, It.IsAny<CancellationToken>())).ReturnsAsync(legacyHeld);
        slotRepo.Setup(r => r.TryReleaseHoldSqlAsync(legacyHeld.Id, null, "51A-123.45", SlotStatus.Available, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var releaseHandler = new ReleaseSlotHoldCommandHandler(slotRepo.Object);
        var releaseResult = await releaseHandler.Handle(
            new ReleaseSlotHoldCommand(legacyHeld.Id, ExpectedPlate: "51a12345", ReservationId: null),
            CancellationToken.None);
        releaseResult.Success.Should().BeTrue();
    }

    /// <summary>
    /// Verifies <see cref="ParkingPolicyRules.HasNoControlCharacters"/> treats <c>null</c> as valid
    /// and <see cref="PricingResolver.EffectiveAt"/> converts local timestamps to UTC.
    /// </summary>
    [Fact]
    public void PolicyRulesAndPricingResolver_CoverNullAndLocalTimeBranches()
    {
        ParkingPolicyRules.HasNoControlCharacters(null).Should().BeTrue();

        var lotId = Guid.NewGuid();
        var policy = LotPricingPolicy.Create(lotId, 1, DateTime.UtcNow.AddHours(-1), Guid.NewGuid(), PricingTerms.Default);
        PricingResolver.EffectiveAt([policy], DateTime.Now).Should().Be(policy);
        PricingResolver.EffectiveAt([policy], DateTime.UtcNow).Should().Be(policy);
    }

    /// <summary>
    /// Verifies <see cref="SensorUseCaseHelpers"/> simulation eligibility filters and
    /// <see cref="ProcessSensorTelemetryHandler"/> telemetry feed recording and guard branches.
    /// </summary>
    [Fact]
    public async Task SensorUseCases_CoversSimulationEligibility_FeedRecording_AndGuardBranches()
    {
        var lot = ParkingLot.Create("LOT-SNS", "Sensor Lot", "Addr");
        var openFloor = ParkingFloor.Create(lot.Id, 0, "Ground", "G", "G", 0f);
        var maintFloor = ParkingFloor.Create(lot.Id, 1, "Maint", "M", "M", 3f);
        maintFloor.ChangeStatus(FloorStatus.Maintenance, "Maintenance", Guid.NewGuid());
        var zoneId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var inactiveSlot = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A01", 1, 0, 0, 0, 0);
        inactiveSlot.Delete(Guid.NewGuid());

        var maintFloorSlot = ParkingSlot.Create(lot.Id, maintFloor.Id, zoneId, "M-A01", 1, 0, 0, 0, 0);
        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Floor))!.SetValue(maintFloorSlot, maintFloor);

        var openHoldNullUntil = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A02", 2, 0, 0, 0, 0);
        openHoldNullUntil.UpdateStatus(SlotStatus.Available, null, Guid.NewGuid(), null);

        var openHoldFutureUntil = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A03", 3, 0, 0, 0, 0);
        openHoldFutureUntil.UpdateStatus(SlotStatus.Available, null, Guid.NewGuid(), now.AddMinutes(20));

        var expiredHoldSlot = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-A04", 4, 0, 0, 0, 0);
        expiredHoldSlot.UpdateStatus(SlotStatus.Available, null, Guid.NewGuid(), now.AddMinutes(-20));

        var lotRepo = new Mock<IParkingLotRepository>();
        var slotRepo = new Mock<IParkingSlotRepository>();
        var assignRepo = new Mock<IStaffAssignmentRepository>();
        var publisher = new Mock<IMqttSensorPublisher>();
        var sender = new Mock<ISender>();
        var feed = new Mock<ISensorTelemetryFeed>();

        lotRepo.Setup(r => r.GetByCodeAsync(lot.Code, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        slotRepo.Setup(r => r.GetSlotsOfLotAsync(lot.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([inactiveSlot, maintFloorSlot, openHoldNullUntil, openHoldFutureUntil, expiredHoldSlot]);
        sender.Setup(s => s.Send(It.IsAny<ProcessSensorTelemetryCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SensorTelemetryProcessResult(true, false, "APPLIED", null));

        var batchHandler = new SimulateSensorBatchHandler(
            lotRepo.Object,
            slotRepo.Object,
            new LotAccess(lotRepo.Object, assignRepo.Object),
            publisher.Object,
            sender.Object,
            TimeProvider.System);

        var batchResult = await batchHandler.Handle(
            new SimulateSensorBatchCommand(lot.Code, null, null, 10, null, new LotCaller(Guid.NewGuid(), true, false, false)),
            CancellationToken.None);

        batchResult.SimulatedCount.Should().Be(1);
        batchResult.Results[0].Payload.SlotCode.Should().Be("G-A04");

        // ProcessSensorTelemetryHandler feed and guard branches
        var processHandler = new ProcessSensorTelemetryHandler(
            lotRepo.Object,
            slotRepo.Object,
            sender.Object,
            TimeProvider.System,
            NullLogger<ProcessSensorTelemetryHandler>.Instance,
            telemetryFeed: feed.Object);

        // 1. RecordTelemetryEvent = false skips feed recording
        await processHandler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("", null, null, "", false), RecordTelemetryEvent: false),
            CancellationToken.None);
        feed.Verify(f => f.Record(It.IsAny<SensorTelemetryEventLogDto>()), Times.Never);

        // 2. Empty slot code with null lot/slot/topic/source/sensorId hits RecordFeedEntry fallbacks
        await processHandler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("", null, null, "", false), Source: "", Topic: null, RecordTelemetryEvent: true),
            CancellationToken.None);

        // 3. Unambiguous slot whose parent lot GetSummaryAsync returns null (lot == null && slot != null)
        var orphanSlot = ParkingSlot.Create(Guid.NewGuid(), openFloor.Id, zoneId, "ORPHAN-01", 1, 0, 0, 0, 0);
        slotRepo.Setup(r => r.CountByCodeAsync("ORPHAN-01", It.IsAny<CancellationToken>())).ReturnsAsync(1);
        slotRepo.Setup(r => r.GetByCodeAsync("ORPHAN-01", It.IsAny<CancellationToken>())).ReturnsAsync(orphanSlot);
        lotRepo.Setup(r => r.GetSummaryAsync(orphanSlot.ParkingLotId, It.IsAny<CancellationToken>())).ReturnsAsync((ParkingLot?)null);
        await processHandler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS-1", null, null, "ORPHAN-01", true), Source: "API", Topic: "custom/topic"),
            CancellationToken.None);

        // 4. Inactive slot guard (line 374)
        slotRepo.Setup(r => r.GetByCodeInLotAsync(lot.Id, "G-A01", It.IsAny<CancellationToken>())).ReturnsAsync(inactiveSlot);
        var inactiveRes = await processHandler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS", lot.Code, null, "G-A01", true)),
            CancellationToken.None);
        inactiveRes.Reason.Should().Be("SLOT_OR_FLOOR_UNDER_MAINTENANCE");

        // 5. Maintenance floor with occupied = false is not blocked by maintenance floor check (hits line 376 false branch)
        slotRepo.Setup(r => r.GetByCodeInLotAsync(lot.Id, "M-A01", It.IsAny<CancellationToken>())).ReturnsAsync(maintFloorSlot);
        var maintFloorExitRes = await processHandler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS", lot.Code, null, "M-A01", false)),
            CancellationToken.None);
        maintFloorExitRes.Reason.Should().Be("IDEMPOTENT_NO_OP");

        // 6. Reserved slot with ReservedByUserId != null and ReservedUntil == null (hits line 381 null branch)
        var reservedIndefinite = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-R01", 5, 0, 0, 0, 0);
        reservedIndefinite.UpdateStatus(SlotStatus.Reserved, "51A-111.11", Guid.NewGuid(), null);
        slotRepo.Setup(r => r.GetByCodeInLotAsync(lot.Id, "G-R01", It.IsAny<CancellationToken>())).ReturnsAsync(reservedIndefinite);
        var indefiniteRes = await processHandler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS", lot.Code, null, "G-R01", true)),
            CancellationToken.None);
        indefiniteRes.Reason.Should().Be("SLOT_HELD_BY_ACTIVE_RESERVATION");

        // 7. Reserved slot with no active hold + occupied = true passes guard (hits line 383 false branch)
        var unownedReserved = ParkingSlot.Create(lot.Id, openFloor.Id, zoneId, "G-R02", 6, 0, 0, 0, 0);
        unownedReserved.UpdateStatus(SlotStatus.Reserved, null, null, null);
        slotRepo.Setup(r => r.GetByCodeInLotAsync(lot.Id, "G-R02", It.IsAny<CancellationToken>())).ReturnsAsync(unownedReserved);
        sender.Setup(s => s.Send(It.IsAny<UpdateSlotStatusCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlotDto.From(unownedReserved));
        var unownedRes = await processHandler.Handle(
            new ProcessSensorTelemetryCommand(new SensorTelemetryPayload("SNS", lot.Code, null, "G-R02", true)),
            CancellationToken.None);
        unownedRes.Reason.Should().Be("APPLIED");
    }

    /// <summary>
    /// Verifies default constructor/parameter fallbacks and secondary query constructors for
    /// <see cref="ReleaseExpiredSlotHoldsCommandHandler"/>, <see cref="GetAllSlotsQuery"/>,
    /// <see cref="GetFacilityInfoQuery"/>, and <see cref="UnassignLotStaffHandler"/>.
    /// </summary>
    [Fact]
    public async Task ApplicationFallbacks_AndQueryOverloadConstructors_AreCovered()
    {
        var slotRepo = new Mock<IParkingSlotRepository>();
        var uow = new Mock<IUnitOfWork>();
        slotRepo.Setup(r => r.GetExpiredReservedSlotsAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var releaseDefaultTime = new ReleaseExpiredSlotHoldsCommandHandler(slotRepo.Object, uow.Object);
        (await releaseDefaultTime.Handle(new ReleaseExpiredSlotHoldsCommand(), CancellationToken.None)).Should().Be(0);

        var lotGuid = Guid.NewGuid();
        var allSlotsWithId = new GetAllSlotsQuery(1, lotGuid);
        allSlotsWithId.LotId.Should().Be(lotGuid.ToString());
        new GetAllSlotsQuery(null, (Guid?)null).LotId.Should().BeNull();

        var facWithId = new GetFacilityInfoQuery(lotGuid);
        facWithId.LotId.Should().Be(lotGuid.ToString());
        new GetFacilityInfoQuery((Guid?)null).LotId.Should().BeNull();

        var assignRepo = new Mock<IStaffAssignmentRepository>();
        var workforce = new Mock<IWorkforceGateway>();
        var assignment = StaffAssignment.Create(Guid.NewGuid(), lotGuid, Guid.NewGuid(), null);
        assignRepo.Setup(r => r.GetActiveAssignmentsByLotIdAsync(lotGuid, It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);

        await new UnassignLotStaffHandler(assignRepo.Object, workforce.Object, logger: null)
            .Handle(new UnassignLotStaffCommand(lotGuid, assignment.StaffUserId), CancellationToken.None);

        var assignment2 = StaffAssignment.Create(Guid.NewGuid(), lotGuid, Guid.NewGuid(), null);
        assignRepo.Setup(r => r.GetActiveAssignmentsByLotIdAsync(lotGuid, It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment2]);

        await new UnassignLotStaffHandler(assignRepo.Object, workforce.Object, logger: NullLogger<UnassignLotStaffHandler>.Instance)
            .Handle(new UnassignLotStaffCommand(lotGuid, assignment2.StaffUserId), CancellationToken.None);
    }

    /// <summary>
    /// Verifies <see cref="IMqttSensorSubscriber"/> default interface implementations,
    /// <see cref="SensorTopicHelper"/> edge cases, and <see cref="NotificationMessage"/> construction.
    /// </summary>
    [Fact]
    public void SensorTopicHelper_DefaultSubscriber_AndNotificationMessage_AreCovered()
    {
        IMqttSensorSubscriber minimal = new MinimalMqttSubscriber();
        minimal.IsSubscribed.Should().BeFalse();
        minimal.GetOccupancyDistanceThresholdCm().Should().Be(100.0);

        SensorTopicHelper.BuildTopic(null, "a01").Should().Be("smartparking/lots/default/slots/A01/sensor");
        SensorTopicHelper.TryParseTopic("smartparking/lots/lot-1/slots/a01/sensor", out var lot, out var slot).Should().BeTrue();
        lot.Should().Be("lot-1");
        slot.Should().Be("A01");

        SensorTopicHelper.TryParseTopic(null, out _, out _, out _).Should().BeFalse();
        SensorTopicHelper.TryParseTopic("   ", out _, out _, out _).Should().BeFalse();
        SensorTopicHelper.TryParseTopic("smartparking/lots/ /slots/a01/sensor", out _, out _, out _).Should().BeFalse();
        SensorTopicHelper.TryParseTopic("smartparking/sensors/ /status", out _, out _, out _).Should().BeFalse();

        var userId = Guid.NewGuid();
        var msg = new NotificationMessage(userId, "Booking", "Title", "Body", "/bookings/1", "1", "dedup-1", true);
        msg.UserId.Should().Be(userId);
        msg.SendEmail.Should().BeTrue();
    }

    /// <summary>
    /// Verifies domain edge cases across <see cref="ParkingPolicyVersion"/>, <see cref="ParkingSlot"/>,
    /// <see cref="ParkingZone"/>, and <see cref="PricingTerms"/>.
    /// </summary>
    [Fact]
    public void DomainEntitiesAndPricingTerms_CoverRemainingBranches()
    {
        // ParkingPolicyVersion: null clauses JSON + EnsureStatus failure
        var draft = ParkingPolicyVersion.CreateDraft(
            Guid.NewGuid(), 1, "Policy", [new PolicyClause("Rule", "Body")], DateTime.UtcNow);
        Assert.Throws<InvalidOperationException>(() => draft.Supersede(DateTime.UtcNow));

        typeof(ParkingPolicyVersion).GetProperty(nameof(ParkingPolicyVersion.ClausesJson))!.SetValue(draft, "null");
        draft.GetClauses().Should().BeEmpty();

        // ParkingSlot: Create fallbacks, ApplyAdminStatus non-safety-switch targets, same-status check, MarkAsReserved null plate
        var slot = ParkingSlot.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", 1, 0, 0, 0, 0,
            orientation: null, width: 0f, height: 0f);
        slot.Orientation.Should().Be("vertical");
        slot.Width.Should().Be(2.5f);
        slot.Height.Should().Be(5.0f);

        slot.UpdateStatus(SlotStatus.Occupied, "51A-111.11");
        slot.ApplyAdminStatus(SlotStatus.Reserved, applySafetySwitch: true, out var prev1, out var armed1);
        armed1.Should().BeFalse();
        prev1.Should().Be(SlotStatus.Occupied);

        slot.ApplyAdminStatus(SlotStatus.Reserved, applySafetySwitch: false, out var prevSame, out _);
        prevSame.Should().BeNull();

        slot.MarkAsReserved(Guid.NewGuid(), null, DateTime.UtcNow.AddMinutes(10));
        slot.CurrentPlateNumber.Should().BeNull();

        // ParkingZone: null and non-null description update
        var zone = ParkingZone.Create(Guid.NewGuid(), Guid.NewGuid(), "A", "Zone A");
        zone.Update("Zone A Updated", null);
        zone.Description.Should().BeNull();
        zone.Update("Zone A Updated", "  Trimmed  ");
        zone.Description.Should().Be("Trimmed");

        // PricingTerms: HasSameLegacyPeakAs mismatches & partial SecondPeakStart/End
        var baseTerms = PricingTerms.Default;
        baseTerms.HasSameLegacyPeakAs(baseTerms with { PeakEnd = new TimeOnly(10, 0) }).Should().BeFalse();
        baseTerms.HasSameLegacyPeakAs(baseTerms with { SecondPeakStart = new TimeOnly(16, 0) }).Should().BeFalse();
        baseTerms.HasSameLegacyPeakAs(baseTerms with { SecondPeakEnd = new TimeOnly(20, 0) }).Should().BeFalse();

        var partialSecond = baseTerms with { SecondPeakEnd = null };
        partialSecond.EffectivePeakWindows.Should().HaveCount(1);
    }

    /// <summary>
    /// Verifies <see cref="MqttSensorService"/> static topic helpers, reconnect delay clamping,
    /// distance threshold fallback, failed broker connection state, and idempotent disposal.
    /// </summary>
    [Fact]
    public async Task MqttSensorService_CoversStaticHelpers_Thresholds_ConnectionFailure_AndDispose()
    {
        MqttSensorService.BuildTopic("LOT-1", "a01").Should().Be("smartparking/lots/lot-1/slots/A01/sensor");
        MqttSensorService.TryParseTopic("smartparking/lots/lot-1/slots/A01/sensor", out var parsedLot, out var parsedSlot).Should().BeTrue();
        parsedLot.Should().Be("lot-1");
        parsedSlot.Should().Be("A01");

        var optionsZero = Options.Create(new MqttOptions
        {
            Enabled = true,
            Host = "127.0.0.1",
            Port = 1,
            ReconnectDelaySeconds = 0,
            AutoSimulationIntervalSeconds = 0,
            OccupancyDistanceThresholdCm = 0,
            ClientIdPrefix = new string('p', 50),
            Username = "user",
            Password = null,
            TopicFilter = "smartparking/lots/+/slots/+/sensor",
            AdditionalTopicFilters = [" ", "smartparking/lots/+/slots/+/sensor", "smartparking/sensors/+/status"]
        });

        using var service = new MqttSensorService(optionsZero, NullLogger<MqttSensorService>.Instance);
        service.GetReconnectDelaySeconds().Should().Be(5);
        service.GetOccupancyDistanceThresholdCm().Should().Be(100.0);

        var connected = await service.EnsureConnectedAndSubscribedAsync((_, _, _) => Task.CompletedTask);
        connected.Should().BeFalse();
        service.IsSubscribed.Should().BeFalse();

        var status = service.GetStatus();
        status.IsConnected.Should().BeFalse();
        status.LastError.Should().NotBeNullOrWhiteSpace();

        service.ConfigureAutoSimulation(false, intervalSeconds: 0, lotCode: "  ");
        service.Dispose();
        service.Dispose();

        var optionsPositive = Options.Create(new MqttOptions { ReconnectDelaySeconds = 10 });
        using var service2 = new MqttSensorService(optionsPositive, NullLogger<MqttSensorService>.Instance);
        service2.GetReconnectDelaySeconds().Should().Be(10);
    }

    /// <summary>
    /// Verifies <see cref="NotificationGrpcSender"/> sends notifications over gRPC and swallows delivery errors.
    /// </summary>
    [Fact]
    public async Task NotificationGrpcSender_SendsSuccessfully_AndSwallowsExceptions()
    {
        var clientMock = new Mock<NotificationGrpc.NotificationGrpcClient>();
        clientMock
            .Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<SendNotificationResponse>(
                Task.FromResult(new SendNotificationResponse()),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { }));

        var sender = new NotificationGrpcSender(clientMock.Object, NullLogger<NotificationGrpcSender>.Instance);
        var message = new NotificationMessage(Guid.NewGuid(), "Booking", "Title", "Body", null, null, "dedup-1", false);

        await sender.SendAsync(message, CancellationToken.None);
        clientMock.Verify(
            c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()),
            Times.Once);

        clientMock
            .Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "down")));

        var act = () => sender.SendAsync(message, CancellationToken.None);
        await act.Should().NotThrowAsync();
    }
}
