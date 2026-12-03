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
    public async Task ProcessAsync_WhenOverstaySessionExists_LeavesSessionOnActualSlotWithoutCreatingOrder()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEndUtc = nowUtc.AddMinutes(-10);
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var session = CreateOverstaySession(lotId, bookedEndUtc, ownerId);
        var originalSlotId = session.SlotId;
        var originalSlotCode = session.SlotCode;

        _sessionRepoMock
            .Setup(r => r.GetOverstaySessionsWithoutRelocationAsync(nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        var created = await CreateProcessor(nowUtc).ProcessAsync();

        created.Should().Be(0);
        session.SlotId.Should().Be(originalSlotId);
        session.SlotCode.Should().Be(originalSlotCode);
        _gatewayMock.Verify(g => g.AssignPenaltySlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _violationRepoMock.Verify(r => r.AddAsync(It.IsAny<SlotViolationRecord>(), It.IsAny<CancellationToken>()), Times.Never);
        _notificationsMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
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
    public async Task ProcessAsync_WhenBookingNotExtendedOrNotFound_StillDoesNotRelocate(bool found)
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEnd = nowUtc.AddMinutes(-10);
        var session = CreateOverstaySession(Guid.NewGuid(), bookedEnd);
        var result = found
            ? new PrepaidBookingLookupResult(PrepaidLookupStatus.Found,
                new PrepaidBookingInfo(session.ReservationId!.Value, "RSV", 10_000, EndTimeUtc: bookedEnd))
            : new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
        var lookup = ArrangeBookingLookup(session, result);

        var created = await CreateProcessor(nowUtc, bookingLookup: lookup.Object).ProcessAsync();

        created.Should().Be(0);
        _gatewayMock.Verify(g => g.AssignPenaltySlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _violationRepoMock.Verify(r => r.AddAsync(It.IsAny<SlotViolationRecord>(), It.IsAny<CancellationToken>()), Times.Never);
    }

}
