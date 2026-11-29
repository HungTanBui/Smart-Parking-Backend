using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.Features.Maintenance;
using SmartParking.Notification.Application.Features.Push;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Domain.Interfaces;
using SmartParking.Notification.Infrastructure.Push;

namespace SmartParking.Notification.Tests.Infrastructure;

public class NotificationPushWorkerTests
{
    [Fact]
    public async Task Maintenance_RequeuePendingPushesAsync_HandlesNullQueueAndEnqueuesOldestFirst()
    {
        var repo = new FakeNotificationRepository();
        var withoutPushQueue = new NotificationMaintenance(repo, Mock.Of<INotificationEmailQueue>(), TimeProvider.System);
        (await withoutPushQueue.RequeuePendingPushesAsync(CancellationToken.None)).Should().Be(0);

        var now = DateTime.UtcNow;
        var newer = UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, "t", "b", null, null, "k1", EmailDeliveryStatus.NotRequested, now.AddMinutes(-1), PushDeliveryStatus.Pending);
        var older = UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, "t", "b", null, null, "k2", EmailDeliveryStatus.NotRequested, now.AddHours(-1), PushDeliveryStatus.Pending);
        var sent = UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, "t", "b", null, null, "k3", EmailDeliveryStatus.NotRequested, now.AddHours(-2), PushDeliveryStatus.Sent);
        repo.Rows.AddRange([newer, older, sent]);

        var queued = new List<Guid>();
        var pushQueue = new Mock<INotificationPushQueue>();
        pushQueue.Setup(q => q.TryEnqueue(It.IsAny<Guid>())).Returns((Guid id) =>
        {
            queued.Add(id);
            return true;
        });

        var withPushQueue = new NotificationMaintenance(repo, Mock.Of<INotificationEmailQueue>(), TimeProvider.System, pushQueue.Object);
        var count = await withPushQueue.RequeuePendingPushesAsync(CancellationToken.None);

        count.Should().Be(2);
        queued.Should().Equal(older.Id, newer.Id);
    }

    [Fact]
    public async Task PushWorker_OneDeliveryFails_ContinuesToNextRequeuedNotification()
    {
        var failedId = Guid.NewGuid();
        var notification = UserNotification.Create(
            Guid.NewGuid(),
            NotificationCategory.Booking,
            "title",
            "body",
            null,
            null,
            "key",
            EmailDeliveryStatus.NotRequested,
            DateTime.UtcNow,
            PushDeliveryStatus.Pending);

        var repo = new Mock<INotificationRepository>();
        var uow = new Mock<IUnitOfWork>();
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        repo.Setup(r => r.GetPendingPushIdsAsync(NotificationMaintenance.MaxRequeuedOnStartup, It.IsAny<CancellationToken>()))
            .ReturnsAsync([failedId, notification.Id]);
        repo.Setup(r => r.GetByIdAsync(failedId, It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("db down"));
        repo.Setup(r => r.GetByIdAsync(notification.Id, It.IsAny<CancellationToken>())).ReturnsAsync(notification);
        repo.Setup(r => r.GetPreferenceAsync(notification.UserId, It.IsAny<CancellationToken>())).ReturnsAsync((NotificationPreference?)null);
        repo.Setup(r => r.GetActivePushDevicesAsync(notification.UserId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).Callback(() => saved.TrySetResult()).ReturnsAsync(1);

        var queue = new NotificationPushQueue();
        var logger = new Mock<ILogger<NotificationPushWorker>>();

        using var services = new ServiceCollection()
            .AddSingleton(repo.Object)
            .AddSingleton(uow.Object)
            .AddSingleton(Mock.Of<INotificationEmailQueue>())
            .AddSingleton<INotificationPushQueue>(queue)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IEnumerable<IPushSender>>([])
            .AddSingleton<ILogger<NotificationPushDelivery>>(NullLogger<NotificationPushDelivery>.Instance)
            .AddTransient<NotificationMaintenance>()
            .AddTransient<NotificationPushDelivery>()
            .BuildServiceProvider();

        using var worker = new NotificationPushWorker(queue, services.GetRequiredService<IServiceScopeFactory>(), logger.Object);
        await worker.StartAsync(default);
        try
        {
            await saved.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            await worker.StopAsync(default);
        }

        notification.PushStatus.Should().Be(PushDeliveryStatus.Skipped);
        logger.Verify(
            l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.Is<Exception>(e => e is IOException), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task PushWorker_RequeueFails_LogsAndKeepsRunningUntilStopped()
    {
        var scopes = new Mock<IServiceScopeFactory>();
        scopes.Setup(s => s.CreateScope()).Throws(new IOException("down"));

        var logger = new Mock<ILogger<NotificationPushWorker>>();
        var logged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        logger.Setup(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(new InvocationAction(_ => logged.TrySetResult()));

        using var worker = new NotificationPushWorker(new NotificationPushQueue(), scopes.Object, logger.Object);
        await worker.StartAsync(default);
        try
        {
            await logged.Task.WaitAsync(TimeSpan.FromSeconds(10));
            worker.ExecuteTask!.IsCompleted.Should().BeFalse();
        }
        finally
        {
            await worker.StopAsync(default);
        }

        scopes.Verify(s => s.CreateScope(), Times.Once);
    }
}
