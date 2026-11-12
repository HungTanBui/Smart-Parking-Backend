using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Infrastructure.Authentication;
using StackExchange.Redis;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class UserSessionServiceRevokeTests
{
    [Fact]
    public async Task RevokeSessionAsync_WhenRedisCommandFails_ShouldThrowServiceUnavailable()
    {
        var db = new Mock<IDatabase>();
        db.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
          .ThrowsAsync(new TimeoutException("redis down"));
        var redis = new Mock<IConnectionMultiplexer>();
        redis.SetupGet(r => r.IsConnected).Returns(true);
        redis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object?>())).Returns(db.Object);
        var service = new UserSessionService(redis.Object, NullLogger<UserSessionService>.Instance);

        Func<Task> act = () => service.RevokeSessionAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public async Task RevokeSessionAsync_WhenRedisSucceeds_ShouldNotThrow()
    {
        var db = new Mock<IDatabase>();
        db.Setup(d => d.KeyDeleteAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>())).ReturnsAsync(true);
        var redis = new Mock<IConnectionMultiplexer>();
        redis.SetupGet(r => r.IsConnected).Returns(true);
        redis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object?>())).Returns(db.Object);
        var service = new UserSessionService(redis.Object, NullLogger<UserSessionService>.Instance);

        Func<Task> act = () => service.RevokeSessionAsync(Guid.NewGuid());

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task CreateSessionAsync_WhenRedisDisconnected_ShouldThrowServiceUnavailable()
    {
        var redis = new Mock<IConnectionMultiplexer>();
        redis.SetupGet(r => r.IsConnected).Returns(false);
        var service = new UserSessionService(redis.Object, NullLogger<UserSessionService>.Instance);

        var act = () => service.CreateSessionAsync(
            Guid.NewGuid(), "127.0.0.1", "Test", "rt-1", TimeSpan.FromMinutes(30), TimeSpan.FromDays(7));

        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }
}
