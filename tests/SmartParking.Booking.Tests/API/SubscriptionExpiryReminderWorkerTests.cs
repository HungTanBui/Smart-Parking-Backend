using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Booking.API.BackgroundServices;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.NotifyExpiringSubscriptions;

namespace SmartParking.Booking.Tests.API;

public class SubscriptionExpiryReminderWorkerTests
{
    private readonly Mock<IServiceScopeFactory> _scopeFactoryMock = new();
    private readonly Mock<IServiceScope> _scopeMock = new();
    private readonly Mock<IServiceProvider> _serviceProviderMock = new();
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<ILogger<SubscriptionExpiryReminderWorker>> _loggerMock = new();
    private readonly SubscriptionExpiryReminderWorker _worker;

    public SubscriptionExpiryReminderWorkerTests()
    {
        _scopeFactoryMock.Setup(f => f.CreateScope()).Returns(_scopeMock.Object);
        _scopeMock.Setup(s => s.ServiceProvider).Returns(_serviceProviderMock.Object);
        _serviceProviderMock.Setup(p => p.GetService(typeof(ISender))).Returns(_senderMock.Object);

        _worker = new SubscriptionExpiryReminderWorker(
            _scopeFactoryMock.Object,
            _loggerMock.Object,
            new BookingOptions { ExpiringReminderIntervalMinutes = 10 });
    }

    [Fact]
    public async Task RunReminderCycleAsync_ShouldInvokeMediatR_AndReturnCount()
    {
        _senderMock.Setup(s => s.Send(It.IsAny<NotifyExpiringSubscriptionsCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(3);

        var result = await _worker.RunReminderCycleAsync(CancellationToken.None);

        result.Should().Be(3);
        _senderMock.Verify(s => s.Send(It.IsAny<NotifyExpiringSubscriptionsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task StartAsync_And_StopAsync_ShouldExecuteGracefully()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = async () => await _worker.StartAsync(cts.Token);
        await act.Should().NotThrowAsync();

        await _worker.StopAsync(CancellationToken.None);
    }
}
