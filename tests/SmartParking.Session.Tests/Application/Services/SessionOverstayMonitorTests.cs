using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Services;

/// <summary>
/// Unit tests for <see cref="SessionOverstayMonitorProcessor"/> and related <see cref="SessionNotifications"/> templates.
/// </summary>
public class SessionOverstayMonitorTests
{
    private readonly Mock<IParkingSessionRepository> _repoMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLotsMock = new();

    public SessionOverstayMonitorTests()
    {
        _repoMock.Setup(r => r.TryClaimPreExpiryReminderAsync(
                It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _notificationsMock.Setup(n => n.TrySendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _parkingLotsMock.Setup(p => p.GetParkingLotNameAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bãi Trung Tâm");
    }

    private static ParkingSession CreateSession(
        DateTime entryTimeUtc,
        Guid? ownerUserId,
        DateTime? bookedEndTimeUtc = null,
        Guid? reservationId = null) =>
        ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A-01",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: "entry.jpg",
            entryCroppedPlatePath: null,
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            ownerUserId: ownerUserId,
            entryTimeUtc: entryTimeUtc,
            reservationId: reservationId,
            bookedEndTimeUtc: bookedEndTimeUtc);

    private SessionOverstayMonitorProcessor CreateProcessor(DateTime nowUtc, OverstayMonitorOptions? options = null) =>
        new(
            _repoMock.Object,
            _notificationsMock.Object,
            NullLogger<SessionOverstayMonitorProcessor>.Instance,
            new FixedTimeProvider(nowUtc),
            options,
            _parkingLotsMock.Object);

    /// <summary>
    /// Verifies that when the monitor is disabled, no repository query or notifications occur.
    /// </summary>
    [Fact]
    public async Task ProcessAsync_WhenDisabled_ReturnsZeroWithoutQuerying()
    {
        var processor = CreateProcessor(DateTime.UtcNow, new OverstayMonitorOptions { Enabled = false });

        var count = await processor.ProcessAsync();

        count.Should().Be(0);
        _repoMock.Verify(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that an empty active-session list returns zero without sending notifications.
    /// </summary>
    [Fact]
    public async Task ProcessAsync_WhenNoActiveSessions_ReturnsZero()
    {
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ParkingSession>());

        var count = await CreateProcessor(FixedTimeProvider.DaytimeUtc).ProcessAsync();

        count.Should().Be(0);
        _notificationsMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies pre-expiry notification is sent within 15 minutes before booked end time,
    /// containing vehicle plate, lot name, local (UTC+7) expiry timestamp, guidance, and milestone dedup key.
    /// </summary>
    [Fact]
    public async Task ProcessAsync_BookedWithinPreExpiryWindow_SendsExpiringSoonWithFullContent()
    {
        var nowUtc = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc); // 17:00 +07:00
        var bookedEnd = nowUtc.AddMinutes(10); // 17:10 02/12/2026 +07:00
        var ownerId = Guid.NewGuid();
        var session = CreateSession(nowUtc.AddHours(-1), ownerId, bookedEnd, Guid.NewGuid());
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        var count = await CreateProcessor(nowUtc).ProcessAsync();

        count.Should().Be(1);
        _notificationsMock.Verify(n => n.TrySendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == ownerId &&
                m.Category == "Session" &&
                m.Title == "Phiên đỗ xe sắp hết hạn" &&
                m.Body.Contains("51K-882.99") &&
                m.Body.Contains("Bãi Trung Tâm") &&
                m.Body.Contains("A-01") &&
                m.Body.Contains("17:10 02/12/2026") &&
                m.Body.Contains("checkout") &&
                m.LinkUrl == "/vehicles" &&
                m.DedupKey == $"session:{session.Id}:expiring:15m:{bookedEnd:yyyyMMddHHmmss}" &&
                m.SendEmail &&
                m.SendPush &&
                m.Priority == "Normal"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that sessions earlier than the pre-expiry window or inside the post-expiry grace gap send no alerts.
    /// </summary>
    [Theory]
    [InlineData(20)]
    [InlineData(-2)]
    public async Task ProcessAsync_OutsideWarningAndStage1Thresholds_SendsNothing(int minutesUntilEnd)
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEnd = nowUtc.AddMinutes(minutesUntilEnd);
        var session = CreateSession(nowUtc.AddHours(-2), Guid.NewGuid(), bookedEnd, Guid.NewGuid());
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        var count = await CreateProcessor(nowUtc).ProcessAsync();

        count.Should().Be(0);
        _notificationsMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies escalating overstay stages 1, 2, and 3 email, push, priority, and dedup keys.
    /// </summary>
    [Theory]
    [InlineData(5, 1, false, "Normal")]
    [InlineData(30, 2, true, "Normal")]
    [InlineData(120, 3, true, "High")]
    public async Task ProcessAsync_BookedOverstayStages_SendExpectedNotifications(
        int overstayMinutes,
        int expectedStage,
        bool expectedEmail,
        string expectedPriority)
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var bookedEnd = nowUtc.AddMinutes(-overstayMinutes);
        var ownerId = Guid.NewGuid();
        var session = CreateSession(bookedEnd.AddHours(-2), ownerId, bookedEnd, Guid.NewGuid());
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        var count = await CreateProcessor(nowUtc).ProcessAsync();

        count.Should().Be(1);
        _notificationsMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == ownerId &&
                m.Title == "Cảnh báo quá hạn đỗ xe" &&
                m.DedupKey == $"session:{session.Id}:overstay-{expectedStage}" &&
                m.SendEmail == expectedEmail &&
                m.SendPush &&
                m.Priority == expectedPriority),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies walk-in sessions parked at or above 24 hours trigger a high-priority long-stay alert.
    /// </summary>
    [Fact]
    public async Task ProcessAsync_WalkInLongStayAtThreshold_SendsHighPriorityAlert()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var ownerId = Guid.NewGuid();
        var session = CreateSession(nowUtc.AddHours(-24), ownerId);
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        var count = await CreateProcessor(nowUtc).ProcessAsync();

        count.Should().Be(1);
        _notificationsMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m =>
                m.UserId == ownerId &&
                m.Title == "Cảnh báo xe đỗ quá lâu" &&
                m.DedupKey == $"session:{session.Id}:longstay-24h" &&
                m.SendEmail &&
                m.SendPush &&
                m.Priority == "High"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies walk-in sessions under the 24-hour threshold and booked sessions without an owner do not send alerts.
    /// </summary>
    [Fact]
    public async Task ProcessAsync_ShortWalkInOrOwnerlessBookedSession_DoesNotSend()
    {
        var nowUtc = FixedTimeProvider.DaytimeUtc;
        var shortWalkIn = CreateSession(nowUtc.AddHours(-10), Guid.NewGuid());
        var ownerlessOverstay = CreateSession(nowUtc.AddHours(-5), null, nowUtc.AddHours(-3), Guid.NewGuid());
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([shortWalkIn, ownerlessOverstay]);

        var count = await CreateProcessor(nowUtc).ProcessAsync();

        count.Should().Be(0);
        SessionNotifications.ExpiringSoon(ownerlessOverstay, nowUtc).Should().BeNull();
        SessionNotifications.OverstayAlert(ownerlessOverstay, nowUtc, 10, 1).Should().BeNull();
        SessionNotifications.LongStayAlert(ownerlessOverstay, 24).Should().BeNull();
    }

    /// <summary>
    /// Verifies default constructor parameters (<c>timeProvider: null</c> and <c>options: null</c>) fall back cleanly.
    /// </summary>
    [Fact]
    public async Task ProcessAsync_WithDefaultTimeProviderAndOptions_ExecutesSweep()
    {
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ParkingSession>());

        var processor = new SessionOverstayMonitorProcessor(
            _repoMock.Object,
            _notificationsMock.Object,
            NullLogger<SessionOverstayMonitorProcessor>.Instance);

        var count = await processor.ProcessAsync();

        count.Should().Be(0);
    }

    [Fact]
    public async Task ProcessAsync_CheckedOutOrCancelledOrExtendedBeyondWindow_SkipsPreExpiryReminder()
    {
        var nowUtc = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var ownerId = Guid.NewGuid();

        var completed = CreateSession(nowUtc.AddHours(-2), ownerId, nowUtc.AddMinutes(10), Guid.NewGuid());
        completed.CompleteCheckOut("51K-882.99", null, null, 98, exitTimeUtc: nowUtc.AddMinutes(-1));

        var cancelled = CreateSession(nowUtc.AddHours(-2), ownerId, nowUtc.AddMinutes(10), Guid.NewGuid());
        cancelled.MarkAsCancelled("User cancelled");

        var extended = CreateSession(nowUtc.AddHours(-2), ownerId, nowUtc.AddMinutes(10), Guid.NewGuid());
        extended.ExtendBookedEndTime(nowUtc.AddMinutes(70));

        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([completed, cancelled, extended]);

        var count = await CreateProcessor(nowUtc).ProcessAsync();

        count.Should().Be(0);
        _notificationsMock.Verify(n => n.TrySendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);

        // Moving close to the new extended deadline triggers reminder with the NEW milestone DedupKey.
        var nearNewEnd = extended.BookedEndTimeUtc!.Value.AddMinutes(-10);
        var countAtNewMilestone = await CreateProcessor(nearNewEnd).ProcessAsync();
        countAtNewMilestone.Should().Be(1);
        _notificationsMock.Verify(n => n.TrySendAsync(
            It.Is<NotificationMessage>(m =>
                m.DedupKey == $"session:{extended.Id}:expiring:15m:{extended.BookedEndTimeUtc.Value:yyyyMMddHHmmss}"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_CustomLeadTime_UsesConfiguredPreExpiryMinutes()
    {
        var nowUtc = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var ownerId = Guid.NewGuid();
        var session = CreateSession(nowUtc.AddHours(-2), ownerId, nowUtc.AddMinutes(25), Guid.NewGuid());
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        var customOptions = new OverstayMonitorOptions { PreExpiryWarningMinutes = 30 };
        var count = await CreateProcessor(nowUtc, customOptions).ProcessAsync();

        count.Should().Be(1);
        _notificationsMock.Verify(n => n.TrySendAsync(
            It.Is<NotificationMessage>(m =>
                m.DedupKey == $"session:{session.Id}:expiring:30m:{session.BookedEndTimeUtc!.Value:yyyyMMddHHmmss}"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_WhenClaimRejectedByRaceOrDeliveryFails_DoesNotSendOrReleasesClaimForRetry()
    {
        var nowUtc = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var ownerId = Guid.NewGuid();
        var bookedEnd = nowUtc.AddMinutes(10);
        var session = CreateSession(nowUtc.AddHours(-1), ownerId, bookedEnd, Guid.NewGuid());
        _repoMock.Setup(r => r.GetActiveSessionsWithOwnerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);

        // 1. Concurrent checkout/extension caused TryClaim to return false -> nothing sent
        _repoMock.Setup(r => r.TryClaimPreExpiryReminderAsync(session.Id, bookedEnd, 15, nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        (await CreateProcessor(nowUtc).ProcessAsync()).Should().Be(0);
        _notificationsMock.Verify(n => n.TrySendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);

        // 2. Claim succeeds but Notification Service fails transiently -> claim is released cleanly for retry
        _repoMock.Setup(r => r.TryClaimPreExpiryReminderAsync(session.Id, bookedEnd, 15, nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _notificationsMock.Setup(n => n.TrySendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        (await CreateProcessor(nowUtc).ProcessAsync()).Should().Be(0);
        _repoMock.Verify(r => r.ReleasePreExpiryReminderClaimAsync(session.Id, bookedEnd, nowUtc, It.IsAny<CancellationToken>()), Times.Once);
    }
}
