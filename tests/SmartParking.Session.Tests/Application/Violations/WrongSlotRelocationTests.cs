using FluentAssertions;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Violations;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Pricing;

namespace SmartParking.Session.Tests.Application.Violations;

public class WrongSlotRelocationTests
{
    private static ParkingSession CreateActiveSession(Guid lotId, Guid slotId, string slotCode, string plate, Guid? ownerUserId = null) =>
        ParkingSession.CreateCheckIn(
            Guid.NewGuid(),
            lotId,
            slotId,
            slotCode,
            plate,
            "entry.jpg",
            null,
            98,
            true,
            SessionPricingSnapshot.Default,
            ownerUserId: ownerUserId);

    [Fact]
    public async Task ReportWrongSlot_CompensatesPenaltyHold_WhenSaveChangesFails()
    {
        var lotId = Guid.NewGuid();
        var originalSlotId = Guid.NewGuid();
        var penaltySlotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, originalSlotId, "G-A02", "51A-123.45");

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A12345", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.HasPendingRelocationForSessionAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var gateway = new Mock<IParkingLotGrpcGateway>();
        gateway.Setup(g => g.AssignPenaltySlotAsync(lotId, "G-A01", "51A-123.45", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssignPenaltySlotResult(true, "OK", Guid.NewGuid(), "G-A01", penaltySlotId, "G-P01"));
        gateway.Setup(g => g.ReleasePenaltyHoldAsync(lotId, penaltySlotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleasePenaltyHoldResult(true, "Released"));

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("DB down"));

        var handler = new ReportWrongSlotCommandHandler(
            sessionRepo.Object,
            violationRepo.Object,
            gateway.Object,
            uow.Object);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new ReportWrongSlotCommand(lotId, "G-A01", "51A-123.45", Guid.NewGuid(), "Staff A"),
            CancellationToken.None));

        gateway.Verify(g => g.ReleasePenaltyHoldAsync(lotId, penaltySlotId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReportWrongSlot_ThrowsBadRequest_WhenVehicleIsInAssignedSlot()
    {
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, Guid.NewGuid(), "G-A02", "51A-123.45");

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A12345", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var handler = new ReportWrongSlotCommandHandler(
            sessionRepo.Object,
            Mock.Of<ISlotViolationRepository>(),
            Mock.Of<IParkingLotGrpcGateway>(),
            Mock.Of<IUnitOfWork>());

        await Assert.ThrowsAsync<BadRequestException>(() => handler.Handle(
            new ReportWrongSlotCommand(lotId, "G-A02", "51A-123.45", Guid.NewGuid(), "Staff A"),
            CancellationToken.None));
    }

    [Fact]
    public async Task ConfirmRelocation_UpdatesSessionSlot_MarksRelocated_AndSendsNotificationWithoutPlate()
    {
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var originalSlotId = Guid.NewGuid();
        var misplacedSlotId = Guid.NewGuid();
        var penaltySlotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, originalSlotId, "G-A02", "51A-123.45", ownerId);
        var record = SlotViolationRecord.CreatePending(
            lotId, session.Id, "51A-123.45", "51A12345",
            originalSlotId, "G-A02",
            misplacedSlotId, "G-A01",
            penaltySlotId, "G-P01",
            Guid.NewGuid(), "Staff A");

        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.GetByIdAsync(record.Id, It.IsAny<CancellationToken>())).ReturnsAsync(record);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var gateway = new Mock<IParkingLotGrpcGateway>();
        gateway.Setup(g => g.CompleteRelocationAsync(
                lotId, originalSlotId, penaltySlotId, misplacedSlotId, "51A-123.45", session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompleteRelocationResult(true, "OK"));

        NotificationMessage? capturedNotification = null;
        var notifier = new Mock<INotificationSender>();
        notifier.Setup(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((m, _) => capturedNotification = m)
            .Returns(Task.CompletedTask);

        var handler = new ConfirmRelocationCommandHandler(
            violationRepo.Object,
            sessionRepo.Object,
            gateway.Object,
            notifier.Object,
            Mock.Of<IUnitOfWork>());

        var dto = await handler.Handle(
            new ConfirmRelocationCommand(record.Id, Guid.NewGuid(), "Staff B"),
            CancellationToken.None);

        dto.Status.Should().Be(nameof(ViolationRelocationStatus.Relocated));
        session.SlotId.Should().Be(penaltySlotId);
        session.SlotCode.Should().Be("G-P01");
        capturedNotification.Should().NotBeNull();
        capturedNotification!.UserId.Should().Be(ownerId);
        capturedNotification.Body.Should().Contain("G-P01");
        capturedNotification.Body.Should().NotContain("51A-123.45");
    }
}
