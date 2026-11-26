using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.Features.Email;
using SmartParking.Notification.Application.Features.Maintenance;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Domain.Interfaces;
using SmartParking.Notification.Infrastructure.Email;

namespace SmartParking.Notification.Tests.Infrastructure;

public class NotificationWorkerEdgeCaseTests
{
    /// <summary>Checks startup re-queueing and that a delivery exception does not stop later notifications.</summary>
    /// <returns>The worker assertion task.</returns>
    [Fact]
    public async Task EmailWorker_OneDeliveryFails_ContinuesToNextRequeuedNotification()
    {
        var failedId = Guid.NewGuid();
        var notification = UserNotification.Create(Guid.NewGuid(), NotificationCategory.Booking, "title", "body", null, null, "key", EmailDeliveryStatus.Pending, DateTime.UtcNow);
        var repo = new Mock<INotificationRepository>(); var uow = new Mock<IUnitOfWork>();
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        repo.Setup(r => r.GetPendingEmailIdsAsync(NotificationMaintenance.MaxRequeuedOnStartup, It.IsAny<CancellationToken>())).ReturnsAsync(new[] { failedId, notification.Id });
        repo.Setup(r => r.GetByIdAsync(failedId, It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("database unavailable"));
        repo.Setup(r => r.GetByIdAsync(notification.Id, It.IsAny<CancellationToken>())).ReturnsAsync(notification);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).Callback(() => saved.TrySetResult()).ReturnsAsync(1);
        var queue = new NotificationEmailQueue(); var logger = new Mock<ILogger<NotificationEmailWorker>>();
        using var services = new ServiceCollection().AddSingleton(repo.Object).AddSingleton(uow.Object)
            .AddSingleton<INotificationEmailQueue>(queue).AddSingleton(TimeProvider.System)
            .AddSingleton(Mock.Of<IRecipientDirectory>()).AddSingleton(Mock.Of<IEmailSender>())
            .AddSingleton<ILogger<NotificationEmailDelivery>>(NullLogger<NotificationEmailDelivery>.Instance)
            .AddTransient<NotificationMaintenance>().AddTransient<NotificationEmailDelivery>().BuildServiceProvider();
        using var worker = new NotificationEmailWorker(queue, services.GetRequiredService<IServiceScopeFactory>(), new ConfigurationBuilder().Build(), logger.Object);
        await worker.StartAsync(default);
        try { await saved.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { await worker.StopAsync(default); }
        notification.EmailStatus.Should().Be(EmailDeliveryStatus.Skipped);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.Is<Exception>(e => e is IOException), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    /// <summary>Checks a startup database outage is logged without stopping the email worker.</summary>
    /// <returns>The worker assertion task.</returns>
    [Fact]
    public async Task EmailWorker_RequeueFails_LogsAndKeepsRunningUntilStopped()
    {
        var scopes = new Mock<IServiceScopeFactory>(); scopes.Setup(s => s.CreateScope()).Throws(new IOException("down"));
        var logger = new Mock<ILogger<NotificationEmailWorker>>();
        var logged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        logger.Setup(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>())).Callback(new InvocationAction(_ => logged.TrySetResult()));
        using var worker = new NotificationEmailWorker(new NotificationEmailQueue(), scopes.Object, new ConfigurationBuilder().Build(), logger.Object);
        await worker.StartAsync(default);
        try { await logged.Task.WaitAsync(TimeSpan.FromSeconds(10)); worker.ExecuteTask!.IsCompleted.Should().BeFalse(); }
        finally { await worker.StopAsync(default); }
        scopes.Verify(s => s.CreateScope(), Times.Once);
    }

    /// <summary>Checks retention runs immediately using configured days and logs failures without faulting the host.</summary>
    /// <param name="fails">Whether cleanup fails.</param>
    /// <returns>The worker assertion task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetentionWorker_Startup_DeletesBeforeConfiguredCutoffAndIsolatesFailure(bool fails)
    {
        var repo = new Mock<INotificationRepository>(); var queue = new Mock<INotificationEmailQueue>();
        DateTime? cutoff = null; var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        repo.Setup(r => r.DeleteCreatedBeforeAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).Returns((DateTime date, CancellationToken _) => { cutoff = date; return fails ? Task.FromException<int>(new IOException("down")) : Task.FromResult(2); });
        var logger = new Mock<ILogger<NotificationRetentionWorker>>();
        logger.Setup(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>())).Callback(new InvocationAction(_ => completed.TrySetResult()));
        using var services = new ServiceCollection().AddSingleton(repo.Object).AddSingleton(queue.Object).AddSingleton(TimeProvider.System).AddTransient<NotificationMaintenance>().BuildServiceProvider();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Notification:RetentionDays"] = "30" }).Build();
        var before = DateTime.UtcNow.AddDays(-30);
        using var worker = new NotificationRetentionWorker(services.GetRequiredService<IServiceScopeFactory>(), config, logger.Object);
        await worker.StartAsync(default);
        try { await completed.Task.WaitAsync(TimeSpan.FromSeconds(10)); worker.ExecuteTask!.IsCompleted.Should().BeFalse(); }
        finally { await worker.StopAsync(default); }
        cutoff.Should().NotBeNull(); cutoff!.Value.Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTime.UtcNow.AddDays(-30));
        repo.Verify(r => r.DeleteCreatedBeforeAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        logger.Verify(l => l.Log(fails ? LogLevel.Error : LogLevel.Information, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
