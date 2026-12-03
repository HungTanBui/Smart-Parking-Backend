using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.Infrastructure.Authentication;
using StackExchange.Redis;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class VneidPendingStoreTests
{
    // Redis offline exercises the in-memory fallback, which must be as atomic as INCR / SET NX
    private static VneidPendingStore OfflineStore()
    {
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(r => r.IsConnected).Returns(false);
        return new VneidPendingStore(redis.Object, NullLogger<VneidPendingStore>.Instance);
    }

    [Fact]
    public async Task IncrementAsync_InParallel_ShouldGiveEveryCallerItsOwnValue()
    {
        // Arrange
        var store = OfflineStore();
        var ticket = Guid.NewGuid().ToString("N");

        // Act
        var values = await Task.WhenAll(Enumerable.Range(0, 50)
            .Select(_ => Task.Run(() => store.IncrementAsync(ticket, "attempts"))));

        // Assert
        values.Should().BeEquivalentTo(Enumerable.Range(1, 50).Select(v => (long)v));
    }

    [Fact]
    public async Task TryStartCooldownAsync_InParallel_ShouldLetOnlyOneCallerThrough()
    {
        // Arrange
        var store = OfflineStore();
        var ticket = Guid.NewGuid().ToString("N");

        // Act
        var started = await Task.WhenAll(Enumerable.Range(0, 50)
            .Select(_ => Task.Run(() => store.TryStartCooldownAsync(ticket, TimeSpan.FromMinutes(1)))));

        // Assert
        started.Count(s => s).Should().Be(1);
    }

    [Fact]
    public async Task RemoveAsync_ShouldClearTheTicketsCounters()
    {
        // Arrange
        var store = OfflineStore();
        var ticket = Guid.NewGuid().ToString("N");
        await store.IncrementAsync(ticket, "attempts");
        await store.TryStartCooldownAsync(ticket, TimeSpan.FromMinutes(1));

        // Act
        await store.RemoveAsync(ticket);

        // Assert
        (await store.IncrementAsync(ticket, "attempts")).Should().Be(1);
        (await store.TryStartCooldownAsync(ticket, TimeSpan.FromMinutes(1))).Should().BeTrue();
    }
}
