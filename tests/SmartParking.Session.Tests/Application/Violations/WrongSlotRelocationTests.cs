using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionTicket;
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
    public async Task ReportWrongSlot_LeavesParkingUntouched_WhenIntentCannotBeSaved()
    {
        var lotId = Guid.NewGuid();
        var originalSlotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, originalSlotId, "G-A02", "51A-123.45");

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A12345", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.HasPendingRelocationForSessionAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var gateway = new Mock<IParkingLotGrpcGateway>();
        gateway.Setup(g => g.ReleaseWrongSlotAsync(lotId, originalSlotId, "G-A01", "51A-123.45", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WrongSlotRelease(true, "OK", Guid.NewGuid()));

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("DB down"));

        var handler = new ReportWrongSlotCommandHandler(
            sessionRepo.Object,
            violationRepo.Object,
            gateway.Object,
            uow.Object);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new ReportWrongSlotCommand(lotId, "G-A01", "51A-123.45", Guid.NewGuid(), "Staff A", ExpectedSessionId: session.Id, ExpectedSlotCode: session.SlotCode),
            CancellationToken.None));

        gateway.Verify(g => g.ReleaseWrongSlotAsync(lotId, originalSlotId, "G-A01", "51A-123.45",
            It.Is<Guid?>(id => id.HasValue), It.IsAny<CancellationToken>()), Times.Never);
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
            new ReportWrongSlotCommand(lotId, "G-A02", "51A-123.45", Guid.NewGuid(), "Staff A", ExpectedSessionId: session.Id, ExpectedSlotCode: session.SlotCode),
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
        gateway.Setup(g => g.GetParkingLotNameAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bãi Xe A");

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
        capturedNotification.LinkUrl.Should().Be("/bookings");
        capturedNotification.Priority.Should().Be("High");
        capturedNotification.Body.Should().Contain("G-P01");
        capturedNotification.Body.Should().Contain("Bãi Xe A");
        capturedNotification.Body.Should().Contain("Cách nhận xe:");
        capturedNotification.Body.Should().NotContain("51A-123.45");
    }

    [Fact]
    public async Task ReportWrongSlot_ReleasesAssignment_AndSendsDriverNotice()
    {
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var originalSlotId = Guid.NewGuid();
        var misplacedSlotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, originalSlotId, "G-A02", "51A-123.45", ownerId);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A12345", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.HasPendingRelocationForSessionAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var gateway = new Mock<IParkingLotGrpcGateway>();
        gateway.Setup(g => g.ReleaseWrongSlotAsync(lotId, originalSlotId, "G-A01", "51A-123.45",
                It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WrongSlotRelease(true, "OK", misplacedSlotId));

        var sentMessages = new List<NotificationMessage>();
        var notifier = new Mock<INotificationSender>();
        notifier.Setup(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((m, _) => sentMessages.Add(m))
            .Returns(Task.CompletedTask);

        var handler = new ReportWrongSlotCommandHandler(
            sessionRepo.Object,
            violationRepo.Object,
            gateway.Object,
            Mock.Of<IUnitOfWork>(),
            notificationSender: notifier.Object);

        var dto = await handler.Handle(
            new ReportWrongSlotCommand(lotId, "G-A01", "51A-123.45", Guid.NewGuid(), "Staff A", ExpectedSessionId: session.Id, ExpectedSlotCode: session.SlotCode),
            CancellationToken.None);

        dto.Type.Should().Be(nameof(ViolationType.WrongSlot));
        session.WrongSlotReportedAtUtc.Should().NotBeNull();
        sessionRepo.Verify(r => r.UpdateAsync(session, It.IsAny<CancellationToken>()), Times.Exactly(2));

        dto.Status.Should().Be(nameof(ViolationRelocationStatus.Penalized));
        dto.OriginalSlotCode.Should().Be("G-A02");
        session.SlotId.Should().BeEmpty();
        session.SlotCode.Should().BeEmpty();
        session.SlotReleased.Should().BeTrue();

        var driverNotice = sentMessages.Single(m => m.UserId == ownerId);
        driverNotice.Title.Should().Be("Xe của bạn đỗ sai vị trí");
        driverNotice.LinkUrl.Should().Be("/bookings");
        driverNotice.Priority.Should().Be("High");
        driverNotice.Body.Should().Contain(session.SessionCode);
        driverNotice.Body.Should().Contain("G-A02");
        driverNotice.Body.Should().Contain("G-A01");
        driverNotice.Body.Should().Contain("phí đỗ được tính gấp đôi");
        driverNotice.Body.Should().NotContain("51A-123.45");
    }

    [Fact]
    public async Task CancelWrongSlotReport_ClearsSessionWrongSlotReportedAt_OnlyForWrongSlotType()
    {
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, Guid.NewGuid(), "G-A02", "51A-123.45", Guid.NewGuid());
        session.MarkWrongSlotReported(FixedTimeProvider.DaytimeUtc);

        var record = SlotViolationRecord.CreatePending(
            lotId, session.Id, "51A-123.45", "51A12345",
            session.SlotId, "G-A02",
            Guid.NewGuid(), "G-A01",
            Guid.NewGuid(), "G-P01",
            Guid.NewGuid(), "Staff A");

        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.GetByIdAsync(record.Id, It.IsAny<CancellationToken>())).ReturnsAsync(record);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var gateway = new Mock<IParkingLotGrpcGateway>();
        gateway.Setup(g => g.ReleasePenaltyHoldAsync(lotId, record.TargetPenaltySlotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleasePenaltyHoldResult(true, "Released"));

        var handler = new CancelWrongSlotReportCommandHandler(
            violationRepo.Object,
            gateway.Object,
            Mock.Of<IUnitOfWork>(),
            sessionRepository: sessionRepo.Object);

        var dto = await handler.Handle(new CancelWrongSlotReportCommand(record.Id, Guid.NewGuid(), "Staff A", "Nhầm"), CancellationToken.None);

        dto.Status.Should().Be(nameof(ViolationRelocationStatus.Cancelled));
        session.WrongSlotReportedAtUtc.Should().BeNull();
        sessionRepo.Verify(r => r.UpdateAsync(session, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReportWrongSlot_WhenSessionNotInLot_ThrowsNotFound()
    {
        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A12345", It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var handler = new ReportWrongSlotCommandHandler(
            sessionRepo.Object,
            Mock.Of<ISlotViolationRepository>(),
            Mock.Of<IParkingLotGrpcGateway>(),
            Mock.Of<IUnitOfWork>());

        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(
            new ReportWrongSlotCommand(Guid.NewGuid(), "B02", "51A-123.45", Guid.NewGuid(), "Staff"),
            CancellationToken.None));
    }

    [Fact]
    public async Task ReportWrongSlot_DuplicateRequest_ReturnsExistingIdempotently_AndRejectsDifferentSlot()
    {
        var lotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, Guid.NewGuid(), "A01", "51A-123.45");
        var existing = SlotViolationRecord.CreatePending(
            lotId, session.Id, "51A-123.45", "51A12345",
            session.SlotId, "A01", Guid.NewGuid(), "B02",
            Guid.Empty, string.Empty, Guid.NewGuid(), "Staff");
        existing.StageSlotRelease();
        existing.FinishSlotRelease(true);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A12345", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.ListBySessionAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([existing]);

        var gateway = new Mock<IParkingLotGrpcGateway>();
        var handler = new ReportWrongSlotCommandHandler(
            sessionRepo.Object, violationRepo.Object, gateway.Object, Mock.Of<IUnitOfWork>());

        var dto = await handler.Handle(
            new ReportWrongSlotCommand(lotId, "B02", "51A-123.45", Guid.NewGuid(), "Staff",
                ExpectedSessionId: session.Id, ExpectedSlotCode: "A01"),
            CancellationToken.None);

        dto.Id.Should().Be(existing.Id);
        dto.Status.Should().Be(nameof(ViolationRelocationStatus.Penalized));
        gateway.Verify(g => g.ReleaseWrongSlotAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Never);

        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(
            new ReportWrongSlotCommand(lotId, "B03", "51A-123.45", Guid.NewGuid(), "Staff",
                ExpectedSessionId: session.Id, ExpectedSlotCode: "A01"),
            CancellationToken.None));
    }

    [Fact]
    public async Task ReportWrongSlot_ChecksChangedAssignmentAndMonthlyFixedSlot()
    {
        var lotId = Guid.NewGuid();
        var originalSlotId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, originalSlotId, "A01", "51A-123.45", "entry.jpg", null, 99, true,
            SessionPricingSnapshot.Default, reservationId: reservationId);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A12345", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.ListBySessionAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SlotViolationRecord>());
        var bookings = new Mock<IPrepaidBookingLookup>();
        var handler = new ReportWrongSlotCommandHandler(
            sessionRepo.Object, violationRepo.Object, Mock.Of<IParkingLotGrpcGateway>(), Mock.Of<IUnitOfWork>(), bookings: bookings.Object);

        // Stale slot code
        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(
            new ReportWrongSlotCommand(lotId, "B02", "51A-123.45", Guid.NewGuid(), "Staff",
                ExpectedSessionId: session.Id, ExpectedSlotCode: "A99"),
            CancellationToken.None));

        // Booking service unavailable
        bookings.Setup(b => b.LookupByReservationIdAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(PrepaidLookupStatus.ServiceUnavailable));
        await Assert.ThrowsAsync<ServiceUnavailableException>(() => handler.Handle(
            new ReportWrongSlotCommand(lotId, "B02", "51A-123.45", Guid.NewGuid(), "Staff",
                ExpectedSessionId: session.Id, ExpectedSlotCode: "A01"),
            CancellationToken.None));

        // Monthly pass fixed slot
        bookings.Setup(b => b.LookupByReservationIdAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(PrepaidLookupStatus.Found,
                new PrepaidBookingInfo(reservationId, "MTH-1", 0, SlotId: originalSlotId, BookingType: "Monthly")));
        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(
            new ReportWrongSlotCommand(lotId, "B02", "51A-123.45", Guid.NewGuid(), "Staff",
                ExpectedSessionId: session.Id, ExpectedSlotCode: "A01"),
            CancellationToken.None));
    }

    [Fact]
    public async Task ReportWrongSlot_ResumesStagedReleaseWithSameOperationIdAfterFailure()
    {
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var originalSlotId = Guid.NewGuid();
        var misplacedSlotId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, originalSlotId, "A01", "51A-123.45", ownerId);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A12345", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var stored = new List<SlotViolationRecord>();
        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.ListBySessionAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => stored);
        violationRepo.Setup(r => r.AddAsync(It.IsAny<SlotViolationRecord>(), It.IsAny<CancellationToken>()))
            .Callback<SlotViolationRecord, CancellationToken>((rec, _) => stored.Add(rec))
            .Returns(Task.CompletedTask);
        violationRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => stored.SingleOrDefault(x => x.Id == id));

        var gateway = new Mock<IParkingLotGrpcGateway>();
        gateway.Setup(g => g.ReleaseWrongSlotAsync(lotId, originalSlotId, "B02", "51A-123.45", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WrongSlotRelease(true, "OK", misplacedSlotId));
        var commitCall = 0;
        gateway.Setup(g => g.ReleaseWrongSlotAsync(lotId, originalSlotId, "B02", "51A-123.45",
                It.Is<Guid?>(id => id.HasValue), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                commitCall++;
                return commitCall == 1
                    ? throw new TimeoutException("Parking timeout")
                    : new WrongSlotRelease(true, "OK", misplacedSlotId);
            });

        var notifier = new Mock<INotificationSender>();
        var handler = new ReportWrongSlotCommandHandler(
            sessionRepo.Object, violationRepo.Object, gateway.Object, Mock.Of<IUnitOfWork>(), notificationSender: notifier.Object);

        await Assert.ThrowsAsync<TimeoutException>(() => handler.Handle(
            new ReportWrongSlotCommand(lotId, "B02", "51A-123.45", Guid.NewGuid(), "Staff",
                ExpectedSessionId: session.Id, ExpectedSlotCode: "A01"),
            CancellationToken.None));

        stored.Should().ContainSingle(r => r.Status == ViolationRelocationStatus.PendingSlotRelease);
        var stagedId = stored[0].Id;

        var dto = await handler.Handle(
            new ReportWrongSlotCommand(lotId, "B02", "51A-123.45", Guid.NewGuid(), "Staff",
                ExpectedSessionId: session.Id, ExpectedSlotCode: "A01"),
            CancellationToken.None);

        dto.Id.Should().Be(stagedId);
        dto.Status.Should().Be(nameof(ViolationRelocationStatus.Penalized));
        session.SlotId.Should().BeEmpty();
        session.SlotCode.Should().BeEmpty();
        gateway.Verify(g => g.ReleaseWrongSlotAsync(lotId, originalSlotId, "B02", "51A-123.45", stagedId, It.IsAny<CancellationToken>()), Times.Exactly(2));
        notifier.Verify(n => n.SendAsync(It.Is<NotificationMessage>(m => m.UserId == ownerId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckOut_BlocksWhilePendingSlotRelease_AndSkipsParkingReleaseAfterDetached()
    {
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var session = CreateActiveSession(lotId, Guid.NewGuid(), "A01", "51A-123.45", ownerId);

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var violationRepo = new Mock<ISlotViolationRepository>();
        violationRepo.Setup(r => r.HasPendingSlotReleaseAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var gateway = new Mock<IParkingLotGrpcGateway>();
        var notifications = new List<NotificationMessage>();
        var notifier = new Mock<INotificationSender>();
        notifier.Setup(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((m, _) => notifications.Add(m))
            .Returns(Task.CompletedTask);

        CheckoutSyncTask? createdSyncTask = null;
        var syncRepo = new Mock<ICheckoutSyncTaskRepository>();
        syncRepo.Setup(r => r.AddAsync(It.IsAny<CheckoutSyncTask>(), It.IsAny<CancellationToken>()))
            .Callback<CheckoutSyncTask, CancellationToken>((t, _) => createdSyncTask = t)
            .Returns(Task.CompletedTask);

        var checkOutHandler = new ConfirmCheckOutCommandHandler(
            sessionRepo.Object, Mock.Of<IUnitOfWork>(), Mock.Of<ISessionImageStorage>(),
            gateway.Object, notifier.Object, NullLogger<ConfirmCheckOutCommandHandler>.Instance,
            syncTaskRepository: syncRepo.Object, violationRepository: violationRepo.Object);

        var cmd = new ConfirmCheckOutCommand(
            session.Id, "51A-123.45", "51A-123.45", null, 98, null, null, null, null,
            ParkingLotId: lotId, StaffUserId: Guid.NewGuid(), StaffName: "Staff A",
            ExitTicketCode: session.SessionCode);

        // Concurrent checkout while PendingSlotRelease is active -> Conflict
        await Assert.ThrowsAsync<ConflictException>(() => checkOutHandler.Handle(cmd, CancellationToken.None));

        // After slot release finishes, session has empty SlotId/SlotCode
        violationRepo.Setup(r => r.HasPendingSlotReleaseAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        session.ReleaseWrongSlotAssignment(DateTime.UtcNow.AddMinutes(-15));

        var result = await checkOutHandler.Handle(cmd, CancellationToken.None);

        result.SlotCode.Should().BeEmpty();
        createdSyncTask.Should().NotBeNull();
        createdSyncTask!.NeedsSlotRelease.Should().BeFalse();
        gateway.Verify(g => g.ReleaseSlotForPlateAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        gateway.Verify(g => g.ReleaseSlotAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);

        var checkoutNotice = notifications.Single(n => n.DedupKey.EndsWith(":checkout", StringComparison.Ordinal));
        checkoutNotice.Body.Should().Contain("(chưa gán ô)");
        checkoutNotice.Body.Should().NotContain("từ ô **");
    }

    [Fact]
    public async Task TicketQuery_AndCombinedOverstayPlusWrongSlotFee_WorkWithoutDoublePenalty()
    {
        var lotId = Guid.NewGuid();
        var entryUtc = new DateTime(2026, 12, 3, 8, 0, 0, DateTimeKind.Utc);
        var bookedEndUtc = entryUtc.AddHours(2);
        var session1 = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "A01", "51A-123.45", "entry.jpg", null, 98, true,
            SessionPricingSnapshot.Default, entryTimeUtc: entryUtc, bookedEndTimeUtc: bookedEndUtc);
        session1.ReleaseWrongSlotAssignment(entryUtc.AddHours(1)); // wrong-slot before overstay

        var sessionRepo = new Mock<IParkingSessionRepository>();
        sessionRepo.Setup(r => r.GetByIdAsync(session1.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session1);
        var gateway = new Mock<IParkingLotGrpcGateway>();
        gateway.Setup(g => g.GetParkingLotNameAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync("Bãi A");
        var ticket = await new GetSessionTicketQueryHandler(sessionRepo.Object, gateway.Object)
            .Handle(new GetSessionTicketQuery(session1.Id), CancellationToken.None);
        ticket.SlotCode.Should().BeEmpty();

        var checkOutUtc = entryUtc.AddHours(3);
        var feeWrongSlotFirst = session1.CalculateFeeAt(checkOutUtc);
        feeWrongSlotFirst.PenaltyStartUtc.Should().Be(entryUtc.AddHours(1));

        // Compare against a session penalized only once from entryUtc+1h without overstay: surcharge must match (billed once).
        var singlePenalty = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "A01", "51A-222.22", "entry.jpg", null, 98, true,
            SessionPricingSnapshot.Default, entryTimeUtc: entryUtc);
        singlePenalty.ReleaseWrongSlotAssignment(entryUtc.AddHours(1));
        var singleFee = singlePenalty.CalculateFeeAt(checkOutUtc);
        feeWrongSlotFirst.PenaltySurchargeVnd.Should().Be(singleFee.PenaltySurchargeVnd);
        feeWrongSlotFirst.FeeVnd.Should().Be(singleFee.FeeVnd);

        // Overstay before wrong-slot: penalty starts at earlier bookedEndUtc (+1h30) instead of wrongSlot (+2h)
        var session2 = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "A01", "51A-333.33", "entry.jpg", null, 98, true,
            SessionPricingSnapshot.Default, entryTimeUtc: entryUtc, bookedEndTimeUtc: entryUtc.AddMinutes(90));
        session2.ReleaseWrongSlotAssignment(entryUtc.AddHours(2));
        var feeOverstayFirst = session2.CalculateFeeAt(checkOutUtc);
        feeOverstayFirst.PenaltyStartUtc.Should().Be(entryUtc.AddMinutes(90));
    }
}
