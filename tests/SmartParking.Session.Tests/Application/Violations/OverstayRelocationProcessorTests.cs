using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Application.Features.Violations;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Violations;

/// <summary>
/// Unit tests for <see cref="OverstayRelocationProcessor"/>.
/// </summary>
public class OverstayRelocationProcessorTests
{
    private readonly Mock<IParkingSessionRepository> _sessionRepoMock = new();
    private readonly Mock<ISlotViolationRepository> _violationRepoMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _gatewayMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private static ParkingSession CreateOverstaySession(
        Guid lotId,
        DateTime bookedEndUtc,
        Guid? ownerUserId = null,
        string plate = "51K-882.99",
        string slotCode = "G-A01") =>
        ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: lotId,
            slotId: Guid.NewGuid(),
            slotCode: slotCode,
            entryLicensePlate: plate,
            entryFullImagePath: "entry.jpg",
            entryCroppedPlatePath: null,
            entryConfidence: 96.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            ownerUserId: ownerUserId,
            entryTimeUtc: bookedEndUtc.AddHours(-2),
            reservationId: Guid.NewGuid(),
            bookedEndTimeUtc: bookedEndUtc);

    private OverstayRelocationProcessor CreateProcessor(
        DateTime nowUtc, OverstayMonitorOptions? options = null, IPrepaidBookingLookup? bookingLookup = null) =>
        new(
            _sessionRepoMock.Object,
            _violationRepoMock.Object,
            _gatewayMock.Object,
            _notificationsMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<OverstayRelocationProcessor>.Instance,
            new FixedTimeProvider(nowUtc),
            options,
            bookingLookup: bookingLookup);

    private Mock<IPrepaidBookingLookup> ArrangeBookingLookup(ParkingSession session, PrepaidBookingLookupResult result)
    {
        _sessionRepoMock
            .Setup(r => r.GetOverstaySessionsWithoutRelocationAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);
        _violationRepoMock
            .Setup(r => r.HasActiveOrRelocatedViolationAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var lookup = new Mock<IPrepaidBookingLookup>();
        lookup.Setup(l => l.LookupByReservationIdAsync(session.ReservationId!.Value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);
        return lookup;
    }

    [Fact]
    public async Task ProcessAsync_WhenBookingWasExtendedButPushMissed_SyncsEndAndDoesNotRelocate()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var session = CreateOverstaySession(Guid.NewGuid(), nowUtc.AddMinutes(-10));
        var tracked = CreateOverstaySession(session.ParkingLotId, nowUtc.AddMinutes(-10));
        var extendedEnd = nowUtc.AddHours(1);
        var lookup = ArrangeBookingLookup(session, new PrepaidBookingLookupResult(PrepaidLookupStatus.Found,
            new PrepaidBookingInfo(session.ReservationId!.Value, "RSV", 10_000, EndTimeUtc: extendedEnd)));
        _sessionRepoMock.Setup(r => r.GetActiveByReservationIdAsync(session.ReservationId!.Value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tracked);

        var created = await CreateProcessor(nowUtc, bookingLookup: lookup.Object).ProcessAsync();

        created.Should().Be(0);
        tracked.BookedEndTimeUtc.Should().Be(extendedEnd);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _gatewayMock.Verify(g => g.AssignPenaltySlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_WhenBookingUnreachable_PostponesRelocation()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var session = CreateOverstaySession(Guid.NewGuid(), nowUtc.AddMinutes(-10));
        var lookup = ArrangeBookingLookup(session, new PrepaidBookingLookupResult(PrepaidLookupStatus.ServiceUnavailable));

        var created = await CreateProcessor(nowUtc, bookingLookup: lookup.Object).ProcessAsync();

        created.Should().Be(0);
        _gatewayMock.Verify(g => g.AssignPenaltySlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_WhenDisabled_ReturnsZeroWithoutQuerying()
    {
        var processor = CreateProcessor(FixedTimeProvider.DaytimeUtc, new OverstayMonitorOptions { Enabled = false });

        var count = await processor.ProcessAsync();

        count.Should().Be(0);
        _sessionRepoMock.Verify(r => r.GetOverstaySessionsWithoutRelocationAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_WhenOverstaySessionExists_CreatesOverstayOrderHoldsSlotAndNotifiesStaffAndDriver()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEndUtc = nowUtc.AddMinutes(-10);
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var staffId1 = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var penaltySlotId = Guid.NewGuid();
        var session = CreateOverstaySession(lotId, bookedEndUtc, ownerId);

        _sessionRepoMock
            .Setup(r => r.GetOverstaySessionsWithoutRelocationAsync(nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);
        _violationRepoMock
            .Setup(r => r.HasActiveOrRelocatedViolationAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _gatewayMock
            .Setup(g => g.AssignPenaltySlotAsync(lotId, session.SlotCode, session.EntryLicensePlate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssignPenaltySlotResult(true, "OK", session.SlotId, session.SlotCode, penaltySlotId, "G-P01"));
        _gatewayMock
            .Setup(g => g.GetParkingLotNameAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bãi A");
        _gatewayMock
            .Setup(g => g.ListLotStaffUserIdsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([staffId1, managerId]);

        SlotViolationRecord? savedRecord = null;
        _violationRepoMock
            .Setup(r => r.AddAsync(It.IsAny<SlotViolationRecord>(), It.IsAny<CancellationToken>()))
            .Callback<SlotViolationRecord, CancellationToken>((rec, _) => savedRecord = rec)
            .Returns(Task.CompletedTask);

        var sentMessages = new List<NotificationMessage>();
        _notificationsMock
            .Setup(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((msg, _) => sentMessages.Add(msg))
            .Returns(Task.CompletedTask);

        var created = await CreateProcessor(nowUtc).ProcessAsync();

        created.Should().Be(1);
        savedRecord.Should().NotBeNull();
        savedRecord!.Type.Should().Be(ViolationType.Overstay);
        savedRecord.Status.Should().Be(ViolationRelocationStatus.PendingRelocation);
        savedRecord.ReportedByStaffId.Should().Be(Guid.Empty);
        savedRecord.ReportedByStaffName.Should().Be("Hệ thống");
        savedRecord.OriginalSlotId.Should().Be(session.SlotId);
        savedRecord.MisplacedSlotId.Should().Be(session.SlotId);
        savedRecord.TargetPenaltySlotId.Should().Be(penaltySlotId);
        savedRecord.TargetPenaltySlotCode.Should().Be("G-P01");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        sentMessages.Where(m => m.Category == "Violation").Should().HaveCount(2);
        sentMessages.Where(m => m.Category == "Violation").Should().OnlyContain(m =>
            (m.UserId == staffId1 || m.UserId == managerId) &&
            m.Priority == "High" &&
            m.SendPush &&
            !m.SendEmail &&
            m.LinkUrl == "/check-in-out" &&
            m.DedupKey == $"violation:{savedRecord.Id}:overstay-relocation:{m.UserId}");

        var driverMsg = sentMessages.Single(m => m.UserId == ownerId);
        driverMsg.Title.Should().Be("Đã hết giờ đặt chỗ");
        driverMsg.LinkUrl.Should().Be("/bookings");
        driverMsg.Priority.Should().Be("High");
        driverMsg.Body.Should().Contain(session.SessionCode);
        driverMsg.Body.Should().Contain(session.SlotCode);
        driverMsg.Body.Should().Contain(bookedEndUtc.AddHours(7).ToString("HH:mm"));
        driverMsg.Body.Should().NotContain("51K-882.99");
    }

    [Fact]
    public async Task ProcessAsync_SecondRunAfterOrderExists_IsIdempotentAndCreatesNothing()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var lotId = Guid.NewGuid();
        var session = CreateOverstaySession(lotId, nowUtc.AddMinutes(-5), Guid.NewGuid());
        var penaltySlotId = Guid.NewGuid();
        var hasViolation = false;

        _sessionRepoMock
            .Setup(r => r.GetOverstaySessionsWithoutRelocationAsync(nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => hasViolation ? Array.Empty<ParkingSession>() : [session]);
        _violationRepoMock
            .Setup(r => r.HasActiveOrRelocatedViolationAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => hasViolation);
        _gatewayMock
            .Setup(g => g.AssignPenaltySlotAsync(lotId, session.SlotCode, session.EntryLicensePlate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssignPenaltySlotResult(true, "OK", session.SlotId, session.SlotCode, penaltySlotId, "G-P01"));
        _violationRepoMock
            .Setup(r => r.AddAsync(It.IsAny<SlotViolationRecord>(), It.IsAny<CancellationToken>()))
            .Callback(() => hasViolation = true)
            .Returns(Task.CompletedTask);
        _gatewayMock
            .Setup(g => g.ListLotStaffUserIdsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Guid.NewGuid()]);

        var processor = CreateProcessor(nowUtc);
        var first = await processor.ProcessAsync();
        var second = await processor.ProcessAsync();

        // Also verify loop-level idempotency when repository query still returns the session.
        _sessionRepoMock
            .Setup(r => r.GetOverstaySessionsWithoutRelocationAsync(nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);
        var third = await processor.ProcessAsync();

        first.Should().Be(1);
        second.Should().Be(0);
        third.Should().Be(0);
        _violationRepoMock.Verify(r => r.AddAsync(It.IsAny<SlotViolationRecord>(), It.IsAny<CancellationToken>()), Times.Once);
        _gatewayMock.Verify(g => g.AssignPenaltySlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_WhenPenaltyZoneFull_SendsRedStaffAlertWithoutCreatingRecordOrThrowing()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var session = CreateOverstaySession(lotId, nowUtc.AddMinutes(-15), Guid.NewGuid(), plate: "51K-882.99", slotCode: "G-A03");

        _sessionRepoMock
            .Setup(r => r.GetOverstaySessionsWithoutRelocationAsync(nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);
        _violationRepoMock
            .Setup(r => r.HasActiveOrRelocatedViolationAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _gatewayMock
            .Setup(g => g.AssignPenaltySlotAsync(lotId, session.SlotCode, session.EntryLicensePlate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssignPenaltySlotResult(false, "Khu phạt đã hết chỗ trống."));
        _gatewayMock
            .Setup(g => g.GetParkingLotNameAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bãi Trung Tâm");
        _gatewayMock
            .Setup(g => g.ListLotStaffUserIdsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([staffId, managerId]);

        var sentMessages = new List<NotificationMessage>();
        _notificationsMock
            .Setup(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((msg, _) => sentMessages.Add(msg))
            .Returns(Task.CompletedTask);

        var created = await CreateProcessor(nowUtc).ProcessAsync();

        created.Should().Be(0);
        _violationRepoMock.Verify(r => r.AddAsync(It.IsAny<SlotViolationRecord>(), It.IsAny<CancellationToken>()), Times.Never);
        sentMessages.Should().HaveCount(2);
        sentMessages.Should().OnlyContain(m =>
            m.Category == "Violation" &&
            m.Priority == "High" &&
            m.SendPush &&
            !m.SendEmail &&
            m.LinkUrl == "/check-in-out" &&
            m.DedupKey == $"violation:{session.Id}:penalty-zone-full:{nowUtc:yyyyMMddHH}:{m.UserId}" &&
            m.Body == "Khu phạt bãi Bãi Trung Tâm hết chỗ – xe ***299 quá giờ tại ô G-A03");
    }

    [Fact]
    public async Task ProcessAsync_WhenBookedEndInFuture_DoesNothing()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var session = CreateOverstaySession(Guid.NewGuid(), nowUtc.AddMinutes(30), Guid.NewGuid());

        _sessionRepoMock
            .Setup(r => r.GetOverstaySessionsWithoutRelocationAsync(nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        var created = await CreateProcessor(nowUtc).ProcessAsync();

        created.Should().Be(0);
        _gatewayMock.Verify(g => g.AssignPenaltySlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _violationRepoMock.Verify(r => r.AddAsync(It.IsAny<SlotViolationRecord>(), It.IsAny<CancellationToken>()), Times.Never);
        _notificationsMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProcessAsync_WhenBookingNotExtendedOrNotFound_StillRelocates(bool found)
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEnd = nowUtc.AddMinutes(-10);
        var session = CreateOverstaySession(Guid.NewGuid(), bookedEnd);
        var result = found
            ? new PrepaidBookingLookupResult(PrepaidLookupStatus.Found,
                new PrepaidBookingInfo(session.ReservationId!.Value, "RSV", 10_000, EndTimeUtc: bookedEnd))
            : new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
        var lookup = ArrangeBookingLookup(session, result);
        _gatewayMock
            .Setup(g => g.AssignPenaltySlotAsync(session.ParkingLotId, session.SlotCode, session.EntryLicensePlate, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssignPenaltySlotResult(true, "OK", session.SlotId, session.SlotCode, Guid.NewGuid(), "G-P01"));
        _gatewayMock
            .Setup(g => g.ListLotStaffUserIdsAsync(session.ParkingLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Guid>());

        var created = await CreateProcessor(nowUtc, bookingLookup: lookup.Object).ProcessAsync();

        created.Should().Be(1);
    }

}
