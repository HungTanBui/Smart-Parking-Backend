using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Booking.API.BackgroundServices;
using SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations;
using Xunit;

namespace SmartParking.Booking.Tests.API;

public class ReservationExpirationWorkerTests
{
    private readonly Mock<IServiceScopeFactory> _scopeFactoryMock = new();
    private readonly Mock<IServiceScope> _scopeMock = new();
    private readonly Mock<IServiceProvider> _serviceProviderMock = new();
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<ILogger<ReservationExpirationWorker>> _loggerMock = new();
    private readonly ReservationExpirationWorker _worker;

    public ReservationExpirationWorkerTests()
    {
        _scopeFactoryMock.Setup(f => f.CreateScope()).Returns(_scopeMock.Object);
        _scopeMock.Setup(s => s.ServiceProvider).Returns(_serviceProviderMock.Object);
        _serviceProviderMock.Setup(p => p.GetService(typeof(ISender))).Returns(_senderMock.Object);

        _worker = new ReservationExpirationWorker(_scopeFactoryMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task ProcessExpiredReservationsAsync_ShouldInvokeMediatR_AndReturnCount()
    {
        _senderMock.Setup(s => s.Send(It.IsAny<ExpirePendingReservationsCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(5);

        var result = await _worker.ProcessExpiredReservationsAsync(CancellationToken.None);

        result.Should().Be(5);
        _senderMock.Verify(s => s.Send(It.IsAny<ExpirePendingReservationsCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task StartAsync_And_StopAsync_ShouldExecuteGracefully()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Immediately cancelled to test graceful shutdown of the background loop

        var act = async () => await _worker.StartAsync(cts.Token);
        await act.Should().NotThrowAsync();

        await _worker.StopAsync(CancellationToken.None);
    }
}

