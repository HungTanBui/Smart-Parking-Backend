using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Parking.Infrastructure.Services;
using StackExchange.Redis;
using Xunit;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Unit tests for <see cref="RedisDistributedLockService"/> verifying lock acquisition, release, and graceful fallbacks.
/// </summary>
public class RedisDistributedLockServiceTests
{
    private readonly Mock<ILogger<RedisDistributedLockService>> _loggerMock;
    private readonly Mock<IConnectionMultiplexer> _redisMock;
    private readonly Mock<IDatabase> _databaseMock;

    /// <summary>
    /// Initializes mocks for Redis connection and database.
    /// </summary>
    public RedisDistributedLockServiceTests()
    {
        _loggerMock = new Mock<ILogger<RedisDistributedLockService>>();
        _redisMock = new Mock<IConnectionMultiplexer>();
        _databaseMock = new Mock<IDatabase>();

        _redisMock.Setup(r => r.IsConnected).Returns(true);
        _redisMock.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(_databaseMock.Object);
    }

    /// <summary>
    /// Verifies that when the Redis connection multiplexer is null, a fallback no-op handle is returned.
    /// </summary>
    [Fact]
    public async Task TryAcquireLockAsync_WhenRedisIsNull_ShouldReturnNonNullFallbackHandle()
    {
        // Arrange
        var service = new RedisDistributedLockService(_loggerMock.Object, redis: null);

        // Act
        var handle = await service.TryAcquireLockAsync("lock:test:1");

        // Assert
        handle.Should().NotBeNull();
        await handle!.DisposeAsync(); // Disposing no-op handle completes gracefully
    }

    /// <summary>
    /// Verifies that when Redis is disconnected, a fallback no-op handle is returned.
    /// </summary>
    [Fact]
    public async Task TryAcquireLockAsync_WhenRedisIsDisconnected_ShouldReturnNonNullFallbackHandle()
    {
        // Arrange
        _redisMock.Setup(r => r.IsConnected).Returns(false);
        var service = new RedisDistributedLockService(_loggerMock.Object, _redisMock.Object);

        // Act
        var handle = await service.TryAcquireLockAsync("lock:test:2");

        // Assert
        handle.Should().NotBeNull();
        await handle!.DisposeAsync();
    }

    /// <summary>
    /// Verifies that when Redis LockTakeAsync succeeds, a lock handle is returned and disposing it invokes LockReleaseAsync.
    /// </summary>
    [Fact]
    public async Task TryAcquireLockAsync_WhenLockTakeSucceeds_ShouldReturnLockHandleAndReleaseOnDispose()
    {
        // Arrange
        var key = "lock:slot:abc";
        _databaseMock
            .Setup(db => db.LockTakeAsync(key, It.IsAny<RedisValue>(), It.IsAny<TimeSpan>(), CommandFlags.None))
            .ReturnsAsync(true);

        _databaseMock
            .Setup(db => db.LockReleaseAsync(key, It.IsAny<RedisValue>(), CommandFlags.None))
            .ReturnsAsync(true);

        var service = new RedisDistributedLockService(_loggerMock.Object, _redisMock.Object);

        // Act
        var handle = await service.TryAcquireLockAsync(key, TimeSpan.FromSeconds(5));

        // Assert
        handle.Should().NotBeNull();

        // Dispose lock handle
        await handle!.DisposeAsync();

        _databaseMock.Verify(db => db.LockReleaseAsync(key, It.IsAny<RedisValue>(), CommandFlags.None), Times.Once);
    }

    /// <summary>
    /// Verifies that when another process already holds the lock (LockTakeAsync returns false), null is returned.
    /// </summary>
    [Fact]
    public async Task TryAcquireLockAsync_WhenLockAlreadyHeld_ShouldReturnNull()
    {
        // Arrange
        var key = "lock:slot:occupied";
        _databaseMock
            .Setup(db => db.LockTakeAsync(key, It.IsAny<RedisValue>(), It.IsAny<TimeSpan>(), CommandFlags.None))
            .ReturnsAsync(false);

        var service = new RedisDistributedLockService(_loggerMock.Object, _redisMock.Object);

        // Act
        var handle = await service.TryAcquireLockAsync(key, TimeSpan.FromSeconds(5));

        // Assert
        handle.Should().BeNull();
    }

    /// <summary>
    /// Verifies that when Redis throws an unexpected exception, the service catches it and returns a fallback handle.
    /// </summary>
    [Fact]
    public async Task TryAcquireLockAsync_WhenRedisThrowsException_ShouldGracefullyFallback()
    {
        // Arrange
        var key = "lock:slot:error";
        _databaseMock
            .Setup(db => db.LockTakeAsync(key, It.IsAny<RedisValue>(), It.IsAny<TimeSpan>(), CommandFlags.None))
            .ThrowsAsync(new RedisException("Connection lost"));

        var service = new RedisDistributedLockService(_loggerMock.Object, _redisMock.Object);

        // Act
        var handle = await service.TryAcquireLockAsync(key, TimeSpan.FromSeconds(5));

        // Assert
        handle.Should().NotBeNull();
        await handle!.DisposeAsync();
    }

    /// <summary>
    /// Verifies that calling DisposeAsync multiple times on the lock handle only releases the lock once.
    /// </summary>
    [Fact]
    public async Task DisposeAsync_WhenCalledMultipleTimes_ShouldCallLockReleaseOnlyOnce()
    {
        // Arrange
        var key = "lock:slot:idempotent";
        _databaseMock
            .Setup(db => db.LockTakeAsync(key, It.IsAny<RedisValue>(), It.IsAny<TimeSpan>(), CommandFlags.None))
            .ReturnsAsync(true);

        _databaseMock
            .Setup(db => db.LockReleaseAsync(key, It.IsAny<RedisValue>(), CommandFlags.None))
            .ReturnsAsync(true);

        var service = new RedisDistributedLockService(_loggerMock.Object, _redisMock.Object);
        var handle = await service.TryAcquireLockAsync(key, TimeSpan.FromSeconds(5));

        // Act
        await handle!.DisposeAsync();
        await handle.DisposeAsync();

        // Assert
        _databaseMock.Verify(db => db.LockReleaseAsync(key, It.IsAny<RedisValue>(), CommandFlags.None), Times.Once);
    }
}

