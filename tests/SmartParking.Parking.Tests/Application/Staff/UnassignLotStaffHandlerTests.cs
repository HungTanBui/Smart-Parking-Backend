using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Parking.Application.Features.Staff;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Parking.Tests.Application.Staff;

/// <summary>
/// Tests for <see cref="UnassignLotStaffHandler"/>.
/// </summary>
public class UnassignLotStaffHandlerTests
{
    /// <summary>
    /// Verifies the assignment is deactivated and updated, the audit entry is recorded, the notifier is told,
    /// and a Workforce failure is logged instead of failing the unassign.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task UnassignLotStaff_DeactivatesUpdatesAuditsNotifiesAndLogsWorkforceFailure()
    {
        var lotId = Guid.NewGuid();
        var assignment = StaffAssignment.Create(Guid.NewGuid(), lotId, Guid.NewGuid(), null);

        var assignRepo = new Mock<IStaffAssignmentRepository>();
        assignRepo.Setup(r => r.GetActiveAssignmentsByLotIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);

        var workforce = new Mock<IWorkforceGateway>();
        workforce.Setup(w => w.ReleaseStaffFromLotAsync(assignment.StaffUserId, lotId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Workforce unavailable"));

        var auditTrail = new Mock<IAuditTrail>();
        var notifier = new Mock<ILotStatusChangedNotifier>();
        var logger = new Mock<ILogger<UnassignLotStaffHandler>>();

        var handler = new UnassignLotStaffHandler(
            assignRepo.Object, workforce.Object, logger.Object, notifier.Object, auditTrail.Object);

        await handler.Handle(new UnassignLotStaffCommand(lotId, assignment.StaffUserId), CancellationToken.None);

        assignment.IsActive.Should().BeFalse();
        assignRepo.Verify(r => r.UpdateAsync(assignment, It.IsAny<CancellationToken>()), Times.Once);
        auditTrail.Verify(a => a.Record(It.Is<AuditEntry>(e =>
            e.Action == AuditActions.StaffRevoke && e.LotId == lotId && e.EntityId == assignment.Id.ToString())), Times.Once);
        notifier.Verify(n => n.NotifyStaffAssignmentChangedAsync(
            It.Is<StaffAssignmentChangedNotice>(x => x.StaffUserId == assignment.StaffUserId),
            false,
            It.IsAny<CancellationToken>()), Times.Once);
        logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that with no optional collaborators the assignment is still deactivated and updated.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task UnassignLotStaff_WithoutOptionalCollaborators_StillDeactivatesAndUpdates()
    {
        var lotId = Guid.NewGuid();
        var assignment = StaffAssignment.Create(Guid.NewGuid(), lotId, Guid.NewGuid(), null);

        var assignRepo = new Mock<IStaffAssignmentRepository>();
        assignRepo.Setup(r => r.GetActiveAssignmentsByLotIdAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);

        var handler = new UnassignLotStaffHandler(
            assignRepo.Object, Mock.Of<IWorkforceGateway>(), logger: NullLogger<UnassignLotStaffHandler>.Instance);

        await handler.Handle(new UnassignLotStaffCommand(lotId, assignment.StaffUserId), CancellationToken.None);

        assignment.IsActive.Should().BeFalse();
        assignRepo.Verify(r => r.UpdateAsync(assignment, It.IsAny<CancellationToken>()), Times.Once);
    }
}
