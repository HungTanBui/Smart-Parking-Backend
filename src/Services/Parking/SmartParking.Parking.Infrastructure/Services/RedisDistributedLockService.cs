using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Infrastructure.Services;

/// <summary>
/// Implements distributed locking using Redis native atomic primitives (LockTakeAsync/LockReleaseAsync).
/// Supports graceful fallback to database optimistic concurrency when Redis is unavailable.
/// </summary>
public class RedisDistributedLockService : IDistributedLockService
{
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<RedisDistributedLockService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RedisDistributedLockService"/> class.
    /// </summary>
    /// <param name="logger">The logger instance for recording lock diagnostic events.</param>
    /// <param name="redis">The optional Redis connection multiplexer instance.</param>
    public RedisDistributedLockService(
        ILogger<RedisDistributedLockService> logger,
        IConnectionMultiplexer? redis = null)
    {
        _logger = logger;
        _redis = redis;
    }

    /// <summary>
    /// Attempts to acquire an exclusive distributed lock for the given resource key.
    /// </summary>
    /// <param name="key">The unique resource key to lock.</param>
    /// <param name="expiry">The duration after which the lock expires automatically. Defaults to 5 seconds.</param>
    /// <returns>
    /// An <see cref="IAsyncDisposable"/> handle that releases the lock upon disposal, or <c>null</c> if the lock is currently held by another worker.
    /// </returns>
    public async Task<IAsyncDisposable?> TryAcquireLockAsync(string key, TimeSpan? expiry = null)
    {
        if (_redis == null || !_redis.IsConnected)
        {
            _logger.LogWarning("Redis is not available. Falling back to database optimistic locking for key '{LockKey}'.", key);
            return NoOpLockHandle.Instance;
        }

        try
        {
            var db = _redis.GetDatabase();
            var token = Guid.NewGuid().ToString("N");
            var lockDuration = expiry ?? TimeSpan.FromSeconds(5);

            var acquired = await db.LockTakeAsync(key, token, lockDuration).ConfigureAwait(false);
            if (!acquired)
            {
                _logger.LogInformation("Failed to acquire distributed lock for key '{LockKey}'. Already held by another process.", key);
                return null;
            }

            return new RedisLockHandle(db, key, token, _logger);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Exception while attempting to acquire Redis lock for key '{LockKey}'. Falling back to database concurrency protection.", key);
            return NoOpLockHandle.Instance;
        }
    }

    /// <summary>
    /// Represents an active Redis distributed lock handle that releases the lock when disposed.
    /// </summary>
    private sealed class RedisLockHandle : IAsyncDisposable
    {
        private readonly IDatabase _db;
        private readonly string _key;
        private readonly string _token;
        private readonly ILogger _logger;
        private int _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="RedisLockHandle"/> class.
        /// </summary>
        /// <param name="db">The Redis database instance.</param>
        /// <param name="key">The resource key.</param>
        /// <param name="token">The unique lock token.</param>
        /// <param name="logger">The logger instance.</param>
        public RedisLockHandle(IDatabase db, string key, string token, ILogger logger)
        {
            _db = db;
            _key = key;
            _token = token;
            _logger = logger;
        }

        /// <summary>
        /// Atomically releases the lock using the unique ownership token.
        /// </summary>
        /// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                await _db.LockReleaseAsync(_key, _token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to release distributed lock for key '{LockKey}'.", _key);
            }
        }
    }

    /// <summary>
    /// A no-op lock handle returned when Redis is unavailable, delegating concurrency control to EF Core optimistic locking.
    /// </summary>
    private sealed class NoOpLockHandle : IAsyncDisposable
    {
        /// <summary>
        /// Shared singleton instance of the <see cref="NoOpLockHandle"/>.
        /// </summary>
        public static readonly NoOpLockHandle Instance = new();

        /// <summary>
        /// Completes immediately as no distributed lock was acquired.
        /// </summary>
        /// <returns>A completed <see cref="ValueTask"/>.</returns>
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

