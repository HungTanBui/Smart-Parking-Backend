using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Booking.API.Controllers;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Booking.Tests.UnitTests.Auditing;

public class AuditingTests
{
    private readonly Mock<IReservationRepository> _reservations = new();
    private readonly Mock<IParkingSlotGateway> _parking = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Mock<IBookingEventPublisher> _events = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly Mock<IAuditLogReader> _reader = new();
    private readonly List<AuditEntry> _recorded = new();

    public AuditingTests() =>
        _audit.Setup(a => a.Record(It.IsAny<AuditEntry>())).Callback<AuditEntry>(_recorded.Add);

    private Reservation SeedConfirmedReservation(Guid ownerId, Guid lotId)
    {
        var now = DateTime.UtcNow;
        var reservation = Reservation.CreatePending(
            parkingLotId: lotId,
            floorId: Guid.NewGuid(),
            zoneId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A-01",
            userId: ownerId,
            plateNumber: "51A-12345",
            vehicleType: "car4",
            startTime: now.AddHours(2),
            endTime: now.AddHours(4),
            totalAmount: 50000);
        reservation.MarkAsConfirmed();
        _reservations.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);
        return reservation;
    }

    private CancelReservationCommandHandler CreateHandler() =>
        new(
            _reservations.Object,
            _parking.Object,
            _uow.Object,
            _notifications.Object,
            new LotAccess(_parking.Object),
            _events.Object,
            paymentClient: null,
            auditTrail: _audit.Object);

    [Fact]
    public async Task CancelReservation_ByManagerOnBehalf_RecordsBeforeAfterLotAndReason_BeforeSaving()
    {
        var ownerId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var reservation = SeedConfirmedReservation(ownerId, lotId);

        _parking.Setup(p => p.GetLotManagerIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(managerId);

        var savedAfterRecord = false;
        _uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => savedAfterRecord = _recorded.Count == 1)
            .ReturnsAsync(1);

        var handler = CreateHandler();
        var caller = new LotCaller(managerId, IsAdmin: false, IsManager: true, IsStaff: false);

        await handler.Handle(
            new CancelReservationCommand(reservation.Id, caller, "Slot maintenance required"),
            CancellationToken.None);

        savedAfterRecord.Should().BeTrue("the audit row must be staged before the single SaveChanges so both commit together");
        var entry = _recorded.Should().ContainSingle().Subject;
        entry.Module.Should().Be(AuditModules.Booking);
        entry.Action.Should().Be(AuditActions.ReservationCancelOnBehalf);
        entry.EntityType.Should().Be("Reservation");
        entry.EntityId.Should().Be(reservation.Id.ToString());
        entry.LotId.Should().Be(lotId);
        entry.Reason.Should().Be("Slot maintenance required");
        AuditLog.SerializeChanges(entry.Before, entry.After)
            .Should().Be("{\"before\":{\"status\":\"Confirmed\",\"refundPercent\":null},\"after\":{\"status\":\"Cancelled\",\"refundPercent\":100}}");
    }

    [Fact]
    public async Task CancelReservation_ByOwner_RecordsNothing()
    {
        var ownerId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var reservation = SeedConfirmedReservation(ownerId, lotId);

        var handler = CreateHandler();
        var caller = new LotCaller(ownerId, IsAdmin: false, IsManager: false, IsStaff: false);

        await handler.Handle(new CancelReservationCommand(reservation.Id, caller), CancellationToken.None);

        _recorded.Should().BeEmpty();
    }

    private AuditLogsController CreateController(Guid userId, string role)
    {
        var controller = new AuditLogsController(_reader.Object, new LotAccess(_parking.Object))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                        new Claim(ClaimTypes.Role, role)
                    ], "TestAuth"))
                }
            }
        };
        return controller;
    }

    [Fact]
    public async Task AuditLogsController_ManagerWithoutLotId_Returns400BadRequest()
    {
        var managerId = Guid.NewGuid();
        var controller = CreateController(managerId, "Manager");

        var result = await controller.List(new AuditLogFilter { LotId = null }, CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task AuditLogsController_ManagerOnAnotherLot_Returns404NotFound()
    {
        var managerId = Guid.NewGuid();
        var otherLotId = Guid.NewGuid();
        _parking.Setup(p => p.GetLotManagerIdAsync(otherLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Guid.NewGuid());

        var controller = CreateController(managerId, "Manager");

        var listResult = await controller.List(new AuditLogFilter { LotId = otherLotId }, CancellationToken.None);
        listResult.Should().BeOfType<NotFoundObjectResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status404NotFound);

        _reader.Setup(r => r.GetAsync(42L, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogDto(
                42L, DateTime.UtcNow, Guid.NewGuid(), "Manager", otherLotId,
                AuditModules.Booking, AuditActions.ReservationCancelOnBehalf, "Reservation",
                Guid.NewGuid().ToString(), "Success", null, null, null, null, null, null));

        var getResult = await controller.Get(42L, CancellationToken.None);
        getResult.Should().BeOfType<NotFoundObjectResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task AuditLogsController_ManagerOnManagedLot_Returns200Ok()
    {
        var managerId = Guid.NewGuid();
        var managedLotId = Guid.NewGuid();
        _parking.Setup(p => p.GetLotManagerIdAsync(managedLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(managerId);
        _reader.Setup(r => r.QueryAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogPage([], null));

        var controller = CreateController(managerId, "Manager");

        var result = await controller.List(new AuditLogFilter { LotId = managedLotId }, CancellationToken.None);
        result.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().BeOfType<ApiResponse<AuditLogPage>>();
    }

    /// <summary>
    /// Verifies that Summary enforces the same lot scoping as List and invokes SummarizeAsync only when allowed.
    /// </summary>
    [Fact]
    public async Task AuditLogsController_Summary_EnforcesLotScopeAndCallsSummarizeOnce()
    {
        // Arrange
        var managerId = Guid.NewGuid();
        var managedLotId = Guid.NewGuid();
        var otherLotId = Guid.NewGuid();
        _parking.Setup(p => p.GetLotManagerIdAsync(managedLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(managerId);
        _parking.Setup(p => p.GetLotManagerIdAsync(otherLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Guid.NewGuid());
        var summary = new AuditLogSummary(
            DateTime.UtcNow.AddDays(-7),
            DateTime.UtcNow,
            1,
            [new AuditActionCount(AuditActions.ReservationStatusChange, "Success", 1)]);
        _reader.Setup(r => r.SummarizeAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(summary);
        var controller = CreateController(managerId, "Manager");
        var allowedFilter = new AuditLogFilter { LotId = managedLotId };

        // Act
        var missingLotResult = await controller.Summary(new AuditLogFilter { LotId = null }, CancellationToken.None);
        var otherLotResult = await controller.Summary(new AuditLogFilter { LotId = otherLotId }, CancellationToken.None);
        var allowedResult = await controller.Summary(allowedFilter, CancellationToken.None);

        // Assert
        missingLotResult.Should().BeOfType<BadRequestObjectResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        otherLotResult.Should().BeOfType<NotFoundObjectResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        allowedResult.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().BeOfType<ApiResponse<AuditLogSummary>>()
            .Which.Data.Should().Be(summary);
        _reader.Verify(
            r => r.SummarizeAsync(
                It.Is<AuditLogFilter>(f => f.LotId == null || f.LotId == otherLotId),
                It.IsAny<CancellationToken>()),
            Times.Never);
        _reader.Verify(r => r.SummarizeAsync(allowedFilter, It.IsAny<CancellationToken>()), Times.Once);
        _reader.Verify(r => r.SummarizeAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
