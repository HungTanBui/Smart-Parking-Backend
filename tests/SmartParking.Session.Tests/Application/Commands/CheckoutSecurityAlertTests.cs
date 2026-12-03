using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Tests for check-out security anomaly notifications and <see cref="ParkingSession.BookedEndTimeUtc"/> propagation.
/// </summary>
public class CheckoutSecurityAlertTests
{
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ISessionImageStorage> _images = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLot = new();
    private readonly Mock<IVehicleGrpcGateway> _vehicles = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Mock<IPrepaidBookingLookup> _prepaid = new();
    private readonly Mock<ILostTicketDocumentRepository> _documents = new();
    private readonly Guid _documentId = Guid.NewGuid();
    private readonly Guid _lotId = Guid.NewGuid();

    private static ParkingSession CreateSession(Guid lotId, Guid? ownerId, Guid? reservationId = null) =>
        ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: lotId,
            slotId: Guid.NewGuid(),
            slotCode: "B-02",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: "e.jpg",
            entryCroppedPlatePath: null,
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            ownerUserId: ownerId,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60),
            reservationId: reservationId);

    /// <summary>
    /// Verifies <see cref="SessionNotifications.CheckoutSecurityAlert"/> handles null owner, normal exits, and anomaly types.
    /// </summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void CheckoutSecurityAlert_BuildsExpectedMessage(bool plateMismatch, bool lostTicket, bool expectedCreated)
    {
        var session = CreateSession(_lotId, Guid.NewGuid());
        session.CompleteCheckOut(
            plateMismatch ? "99Z-999.99" : "51K-882.99",
            null,
            null,
            95.0,
            exitTimeUtc: FixedTimeProvider.DaytimeUtc);

        var alert = SessionNotifications.CheckoutSecurityAlert(session, plateMismatch, lostTicket);

        if (!expectedCreated)
        {
            alert.Should().BeNull();
            return;
        }

        alert.Should().NotBeNull();
        alert!.Title.Should().Be("Cảnh báo an ninh khi xe ra bãi");
        alert.DedupKey.Should().Be($"session:{session.Id}:security-alert");
        alert.SendEmail.Should().BeTrue();
        alert.SendPush.Should().BeTrue();
        alert.Priority.Should().Be("High");
        alert.Body.Should().Contain(session.SessionCode).And.Contain(session.SlotCode);
        alert.Body.Should().NotContain("51K-882.99");
        alert.Body.Should().NotContain("99Z-999.99");
    }

    /// <summary>
    /// Verifies <see cref="SessionNotifications.CheckoutSecurityAlert"/> returns null when no owner is registered.
    /// </summary>
    [Fact]
    public void CheckoutSecurityAlert_WithoutOwner_ReturnsNull()
    {
        var session = CreateSession(_lotId, ownerId: null);

        SessionNotifications.CheckoutSecurityAlert(session, plateMismatch: true, lostTicket: true).Should().BeNull();
    }

    /// <summary>
    /// Verifies check-in persists the matched booking's <see cref="PrepaidBookingInfo.EndTimeUtc"/> on the session
    /// and sets <c>SendPush: true</c> on the check-in notification.
    /// </summary>
    [Fact]
    public async Task CheckIn_WithBookedEndTime_PersistsBookedEndTimeAndSendsPush()
    {
        var ownerId = Guid.NewGuid();
        var endTimeUtc = FixedTimeProvider.DaytimeUtc.AddHours(3);
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV-10", 30_000, EndTimeUtc: endTimeUtc);
        ParkingSession? saved = null;

        _sessions.Setup(r => r.AddAsync(It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()))
            .Callback<ParkingSession, CancellationToken>((s, _) => saved = s)
            .Returns(Task.CompletedTask);
        _parkingLot.Setup(g => g.OccupySlotAsync(_lotId, "B-02", It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "Occupied", Guid.NewGuid(), "B-02", _lotId, SessionPricingSnapshot.Default));
        _vehicles.Setup(v => v.GetVehicleByPlateAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegisteredVehicleInfo("v1", ownerId, "51K-882.99", "Car"));
        _prepaid.Setup(p => p.FindAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(booking);

        var handler = new ConfirmCheckInCommandHandler(
            _sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object, _vehicles.Object,
            _notifications.Object, NullLogger<ConfirmCheckInCommandHandler>.Instance, _prepaid.Object);

        await handler.Handle(new ConfirmCheckInCommand(
            "51K-882.99", "B-02", 95, true, null, null, null, null, _lotId, Guid.NewGuid(), "Staff"), CancellationToken.None);

        saved.Should().NotBeNull();
        saved!.BookedEndTimeUtc.Should().Be(endTimeUtc);
        _notifications.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.DedupKey == $"session:{saved.Id}:checkin" && m.SendPush),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies check-out captures <see cref="PrepaidBookingInfo.EndTimeUtc"/> when linking a reservation,
    /// sends <see cref="SessionNotifications.CheckedOut"/> with <c>SendPush: true</c>, and dispatches security alerts
    /// for plate mismatch and/or lost ticket even when fee reconciliation is pending.
    /// </summary>
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public async Task CheckOut_WithSecurityAnomaly_SendsSecurityAlertRegardlessOfPendingReconciliation(
        bool plateMismatch,
        bool lostTicket,
        bool serviceUnavailable)
    {
        var ownerId = Guid.NewGuid();
        var session = CreateSession(_lotId, ownerId);

        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _parkingLot.Setup(g => g.ReleaseSlotForPlateAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseSlotResult(true, "Released"));

        var lookupStatus = serviceUnavailable ? PrepaidLookupStatus.ServiceUnavailable : PrepaidLookupStatus.NotFound;
        _prepaid.Setup(p => p.LookupForStayAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(lookupStatus));

        // A walk-in lost ticket needs at least one stored ID document photo of this session.
        _documents.Setup(d => d.GetValidIdsAsync(session.Id, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { _documentId });

        var handler = new ConfirmCheckOutCommandHandler(
            _sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object, _notifications.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime, _prepaid.Object,
            lostTicketDocuments: _documents.Object);

        await handler.Handle(new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: string.Empty,
            ExitLicensePlate: plateMismatch ? "99Z-999.99" : "51K-882.99",
            AssignedSlot: null,
            Confidence: 95,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: _lotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff",
            CallerRole: "Staff",
            FeeOverrideReason: null,
            ConfirmPlateMismatch: plateMismatch,
            ExitTicketCode: lostTicket ? null : session.SessionCode,
            LostTicketReason: lostTicket ? "Khách làm rơi vé giấy" : null,
            LostTicketDocumentIds: lostTicket ? [_documentId] : null), CancellationToken.None);

        if (!serviceUnavailable)
        {
            _notifications.Verify(n => n.SendAsync(
                It.Is<NotificationMessage>(m => m.DedupKey == $"session:{session.Id}:checkout" && m.SendPush),
                It.IsAny<CancellationToken>()), Times.Once);
        }
        else
        {
            _notifications.Verify(n => n.SendAsync(
                It.Is<NotificationMessage>(m => m.DedupKey == $"session:{session.Id}:checkout"),
                It.IsAny<CancellationToken>()), Times.Never);
        }

        _notifications.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == ownerId &&
                m.DedupKey == $"session:{session.Id}:security-alert" &&
                m.SendEmail &&
                m.SendPush &&
                m.Priority == "High"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies linking an overlapping hourly reservation at check-out captures <see cref="ParkingSession.BookedEndTimeUtc"/>.
    /// </summary>
    [Fact]
    public async Task CheckOut_LinkingOverlappingReservation_CapturesBookedEndTimeUtc()
    {
        var ownerId = Guid.NewGuid();
        var session = CreateSession(_lotId, ownerId);
        var bookedEnd = FixedTimeProvider.DaytimeUtc.AddHours(2);
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV-20", 30_000, EndTimeUtc: bookedEnd);

        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _parkingLot.Setup(g => g.ReleaseSlotForPlateAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseSlotResult(true, "Released"));
        _prepaid.Setup(p => p.LookupForStayAsync(It.IsAny<string>(), _lotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingLookupResult(PrepaidLookupStatus.Found, booking));

        var handler = new ConfirmCheckOutCommandHandler(
            _sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object, _notifications.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime, _prepaid.Object);

        await handler.Handle(new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: string.Empty,
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: null,
            Confidence: 95,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: _lotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff",
            CallerRole: "Staff",
            FeeOverrideReason: null), CancellationToken.None);

        session.ReservationId.Should().Be(booking.ReservationId);
        session.BookedEndTimeUtc.Should().Be(bookedEnd);
    }

    /// <summary>
    /// Verifies normal check-out sends <see cref="SessionNotifications.CheckedOut"/> with push enabled and no security alert.
    /// </summary>
    [Fact]
    public async Task CheckOut_NormalExit_DoesNotSendSecurityAlert()
    {
        var ownerId = Guid.NewGuid();
        var session = CreateSession(_lotId, ownerId);
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _parkingLot.Setup(g => g.ReleaseSlotForPlateAsync(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReleaseSlotResult(true, "Released"));

        var handler = new ConfirmCheckOutCommandHandler(
            _sessions.Object, _unitOfWork.Object, _images.Object, _parkingLot.Object, _notifications.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime);

        await handler.Handle(new ConfirmCheckOutCommand(
            SessionId: session.Id,
            EntryLicensePlate: string.Empty,
            ExitLicensePlate: "51K-882.99",
            AssignedSlot: null,
            Confidence: 95,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: _lotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff",
            CallerRole: "Staff",
            FeeOverrideReason: null,
            ExitTicketCode: session.SessionCode), CancellationToken.None);

        _notifications.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.DedupKey == $"session:{session.Id}:checkout" && m.SendPush),
            It.IsAny<CancellationToken>()), Times.Once);
        _notifications.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.DedupKey == $"session:{session.Id}:security-alert"),
            It.IsAny<CancellationToken>()), Times.Never);
    }
}
