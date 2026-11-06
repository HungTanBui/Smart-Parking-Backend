using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.Features.Maintenance;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Tests.Application;

/// <summary>
/// Startup re-queue of Pending emails and the retention cutoff.
/// </summary>
public class NotificationMaintenanceTests
{
    private static readonly DateTime Now = new(2026, 11, 6, 3, 0, 0, DateTimeKind.Utc);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakeNotificationRepository _repo = new();
    private readonly List<Guid> _queued = [];

    private NotificationMaintenance Maintenance(bool queueAccepts = true)
    {
        var queue = new Mock<INotificationEmailQueue>();
        queue.Setup(q => q.TryEnqueue(It.IsAny<Guid>())).Returns((Guid id) =>
        {
            if (queueAccepts)
            {
                _queued.Add(id);
            }

            return queueAccepts;
        });
        return new NotificationMaintenance(_repo, queue.Object, new FixedClock());
    }

    private UserNotification Add(EmailDeliveryStatus status, DateTime createdAt)
    {
        var n = UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, "t", "b", null, null, Guid.NewGuid().ToString(), status, createdAt);
        _repo.Rows.Add(n);
        return n;
    }

    [Fact]
    public async Task RequeuePending_ShouldQueueOnlyPending_OldestFirst()
    {
        var newer = Add(EmailDeliveryStatus.Pending, Now.AddMinutes(-1));
        Add(EmailDeliveryStatus.Sent, Now.AddHours(-3));
        Add(EmailDeliveryStatus.Disabled, Now.AddHours(-3));
        var older = Add(EmailDeliveryStatus.Pending, Now.AddHours(-2));

        var count = await Maintenance().RequeuePendingEmailsAsync(CancellationToken.None);

        count.Should().Be(2);
        _queued.Should().Equal(older.Id, newer.Id);
    }

    [Fact]
    public async Task RequeuePending_ShouldBeBounded()
    {
        for (var i = 0; i < NotificationMaintenance.MaxRequeuedOnStartup + 10; i++)
        {
            Add(EmailDeliveryStatus.Pending, Now.AddSeconds(-i));
        }

        var count = await Maintenance().RequeuePendingEmailsAsync(CancellationToken.None);

        count.Should().Be(NotificationMaintenance.MaxRequeuedOnStartup);
    }

    [Fact]
    public async Task RequeuePending_WhenQueueFull_ShouldCountOnlyAccepted()
    {
        Add(EmailDeliveryStatus.Pending, Now);

        (await Maintenance(queueAccepts: false).RequeuePendingEmailsAsync(CancellationToken.None)).Should().Be(0);
    }

    [Theory]
    [InlineData(90, 90)]
    [InlineData(30, 30)]
    [InlineData(0, NotificationMaintenance.DefaultRetentionDays)]
    [InlineData(-5, NotificationMaintenance.DefaultRetentionDays)]
    [InlineData(int.MaxValue, NotificationMaintenance.MaxRetentionDays)]
    public void RetentionCutoff_ShouldBeNowMinusDays(int configured, int expectedDays)
    {
        Maintenance().RetentionCutoff(configured).Should().Be(Now.AddDays(-expectedDays));
    }

    [Fact]
    public async Task DeleteExpired_ShouldDeleteOnlyRowsOlderThanTheCutoff()
    {
        var cutoff = Now.AddDays(-90);
        Add(EmailDeliveryStatus.Sent, cutoff.AddSeconds(-1));
        var atCutoff = Add(EmailDeliveryStatus.Sent, cutoff);
        var recent = Add(EmailDeliveryStatus.Sent, Now.AddDays(-1));

        var deleted = await Maintenance().DeleteExpiredAsync(90, CancellationToken.None);

        deleted.Should().Be(1);
        _repo.Rows.Should().BeEquivalentTo([atCutoff, recent]);
    }
}
