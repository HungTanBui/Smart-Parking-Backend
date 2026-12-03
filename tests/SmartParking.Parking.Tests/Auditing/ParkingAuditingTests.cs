using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Parking.API.Authorization;
using SmartParking.Parking.API.Controllers;
using SmartParking.Parking.Application.Common.Interfaces;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.ParkingLots.Commands.AssignLotManager;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Parking.Tests.Auditing;

public class ParkingAuditingTests
{
    private readonly Mock<IParkingLotRepository> _lots = new();
    private readonly Mock<IStaffAssignmentRepository> _assignments = new();
    private readonly Mock<IAuditLogReader> _reader = new();
    private readonly Guid _manager = Guid.NewGuid();
    private readonly Guid _ownLot = Guid.NewGuid();

    public ParkingAuditingTests()
    {
        _lots.Setup(l => l.IsManagedByAsync(_ownLot, _manager, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _reader.Setup(r => r.QueryAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogPage(Array.Empty<AuditLogDto>(), null));
    }

    [Fact]
    public async Task AssignManager_RecordsPreviousAndNewManager_BeforeSaving()
    {
        var lot = ParkingLot.Create("LOT-AU", "Bãi nhật ký", "1 Đường A", 2);
        var newManager = Guid.NewGuid();
        _lots.Setup(l => l.GetForUpdateAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        var recorded = new List<AuditEntry>();
        var audit = new Mock<IAuditTrail>();
        audit.Setup(a => a.Record(It.IsAny<AuditEntry>())).Callback<AuditEntry>(recorded.Add);
        var unitOfWork = new Mock<IUnitOfWork>();
        var savedAfterRecord = false;
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => savedAfterRecord = recorded.Count == 1).ReturnsAsync(1);
        var slots = new Mock<IParkingSlotRepository>();
        slots.Setup(s => s.GetStatusCountsByLotsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, LotSlotCounts>());

        await new AssignLotManagerHandler(_lots.Object, slots.Object, unitOfWork.Object, audit.Object)
            .Handle(new AssignLotManagerCommand(lot.Id, Guid.NewGuid(), newManager), CancellationToken.None);

        savedAfterRecord.Should().BeTrue();
        var entry = recorded.Should().ContainSingle().Subject;
        entry.Action.Should().Be(AuditActions.LotManagerAssign);
        entry.LotId.Should().Be(lot.Id);
        AuditLog.SerializeChanges(entry.Before, entry.After).Should().Contain(newManager.ToString());
    }

    private AuditLogsController Controller(string role) =>
        new(_reader.Object, new LotAccess(_lots.Object, _assignments.Object))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, _manager.ToString()),
                        new Claim(ClaimTypes.Role, role)
                    }, "test"))
                }
            }
        };

    [Fact]
    public async Task Manager_WithoutLot_Is400_OtherLot_Is404_OwnLot_Is200()
    {
        var controller = Controller("Manager");

        (await controller.List(new AuditLogFilter(), default)).Should().BeOfType<BadRequestObjectResult>();
        (await controller.List(new AuditLogFilter { LotId = Guid.NewGuid() }, default)).Should().BeOfType<NotFoundObjectResult>();
        (await controller.List(new AuditLogFilter { LotId = _ownLot }, default)).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Manager_CannotOpenRowOfAnotherLot()
    {
        _reader.Setup(r => r.GetAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(new AuditLogDto(5, DateTime.UtcNow, null, null,
            Guid.NewGuid(), "parking", AuditActions.PricingUpdate, "LotPricingPolicy", "1", "Success", null, null, null, null, null, "{}"));

        (await Controller("Manager").Get(5, default)).Should().BeOfType<NotFoundObjectResult>();
        (await Controller("Admin").Get(5, default)).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public void DeniedAccess_IsAuditedOncePerManagerLotAndMinute()
    {
        var manager = Guid.NewGuid();
        var lot = Guid.NewGuid();
        var now = new DateTime(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);

        ManagedLotAccessFilter.ShouldAuditDenied(manager, lot, now).Should().BeTrue();
        ManagedLotAccessFilter.ShouldAuditDenied(manager, lot, now.AddSeconds(30)).Should().BeFalse();
        ManagedLotAccessFilter.ShouldAuditDenied(manager, Guid.NewGuid(), now.AddSeconds(30)).Should().BeTrue();
        ManagedLotAccessFilter.ShouldAuditDenied(manager, lot, now.AddMinutes(2)).Should().BeTrue();
    }

    /// <summary>
    /// Verifies that Summary enforces the same lot scoping as List and calls SummarizeAsync once for an allowed lot.
    /// </summary>
    [Fact]
    public async Task Manager_Summary_WithoutLot_Is400_OtherLot_Is404_OwnLot_Is200()
    {
        // Arrange
        var otherLot = Guid.NewGuid();
        var summary = new AuditLogSummary(
            DateTime.UtcNow.AddDays(-7),
            DateTime.UtcNow,
            1,
            [new AuditActionCount(AuditActions.PricingUpdate, "Success", 1)]);
        _reader.Setup(r => r.SummarizeAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(summary);
        var controller = Controller("Manager");
        var ownLotFilter = new AuditLogFilter { LotId = _ownLot };

        // Act
        var missingLotResult = await controller.Summary(new AuditLogFilter(), default);
        var otherLotResult = await controller.Summary(new AuditLogFilter { LotId = otherLot }, default);
        var ownLotResult = await controller.Summary(ownLotFilter, default);

        // Assert
        missingLotResult.Should().BeOfType<BadRequestObjectResult>();
        otherLotResult.Should().BeOfType<NotFoundObjectResult>();
        ownLotResult.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().BeOfType<ApiResponse<AuditLogSummary>>()
            .Which.Data.Should().Be(summary);
        _reader.Verify(
            r => r.SummarizeAsync(
                It.Is<AuditLogFilter>(f => f.LotId == null || f.LotId == otherLot),
                It.IsAny<CancellationToken>()),
            Times.Never);
        _reader.Verify(r => r.SummarizeAsync(ownLotFilter, It.IsAny<CancellationToken>()), Times.Once);
        _reader.Verify(r => r.SummarizeAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
