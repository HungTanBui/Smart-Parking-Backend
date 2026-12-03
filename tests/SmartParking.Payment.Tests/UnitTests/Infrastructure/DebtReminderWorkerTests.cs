using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Common.Settings;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure;
using SmartParking.Payment.Infrastructure.BackgroundServices;
using SmartParking.Payment.Infrastructure.Services;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class DebtReminderWorkerTests
{
    [Fact]
    public async Task ProcessOnceAsync_ShouldResolveProcessorAndReturnDispatchedCount()
    {
        var sessionGateway = new Mock<ISessionGateway>();
        var paymentRepo = new Mock<IPaymentRepository>();
        var notificationSender = new Mock<INotificationSender>();

        var sessionId = Guid.NewGuid();
        sessionGateway.Setup(g => g.GetCompletedSessionsWithFeeAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new CompletedSessionDebtInfo(sessionId, "SES-W1", Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow.AddHours(-2), 30000)
            });
        paymentRepo.Setup(r => r.GetExpiredDebtTransactionsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());
        paymentRepo.Setup(r => r.GetPaidOrderReferenceIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string>());

        var services = new ServiceCollection()
            .AddSingleton(sessionGateway.Object)
            .AddSingleton(paymentRepo.Object)
            .AddSingleton(notificationSender.Object)
            .AddSingleton(new DebtReminderOptions())
            .AddScoped<DebtReminderProcessor>(_ => new DebtReminderProcessor(
                sessionGateway.Object,
                paymentRepo.Object,
                notificationSender.Object,
                NullLogger<DebtReminderProcessor>.Instance))
            .BuildServiceProvider();

        var worker = new DebtReminderWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            new DebtReminderOptions { PollIntervalMinutes = 15 },
            NullLogger<DebtReminderWorker>.Instance);

        var count = await worker.ProcessOnceAsync(CancellationToken.None);

        count.Should().Be(1);
        notificationSender.Verify(s => s.SendAsync(
            It.Is<PaymentNotificationMessage>(m => m.ReferenceId == sessionId.ToString()),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task StartAndStopAsync_ShouldRunAndShutdownCleanly()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var worker = new DebtReminderWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            new DebtReminderOptions { PollIntervalMinutes = 60 },
            NullLogger<DebtReminderWorker>.Instance);

        using var cts = new CancellationTokenSource();
        await worker.StartAsync(cts.Token);
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public void AddPaymentInfrastructure_ShouldRegisterNotificationClientSenderAndDebtReminderOptions()
    {
        var configEnabled = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GrpcServices:NotificationUrl"] = "http://localhost:5109",
                ["DEBT_REMINDER_ENABLED"] = "true",
                ["DEBT_REMINDER_POLL_MINUTES"] = "10"
            })
            .Build();

        var servicesEnabled = new ServiceCollection();
        servicesEnabled.AddPaymentApplication();
        servicesEnabled.AddPaymentInfrastructure(configEnabled);

        servicesEnabled.Should().Contain(d => d.ServiceType == typeof(NotificationGrpc.NotificationGrpcClient));
        servicesEnabled.Should().Contain(d => d.ServiceType == typeof(INotificationSender) && d.ImplementationType == typeof(NotificationGrpcSender));
        servicesEnabled.Should().Contain(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(DebtReminderWorker));

        using var provider = servicesEnabled.BuildServiceProvider();
        var options = provider.GetRequiredService<DebtReminderOptions>();
        options.Enabled.Should().BeTrue();
        options.PollIntervalMinutes.Should().Be(10);

        var configDisabled = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DEBT_REMINDER_ENABLED"] = "false"
            })
            .Build();

        var servicesDisabled = new ServiceCollection();
        servicesDisabled.AddPaymentInfrastructure(configDisabled);
        servicesDisabled.Should().NotContain(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(DebtReminderWorker));
    }
}
