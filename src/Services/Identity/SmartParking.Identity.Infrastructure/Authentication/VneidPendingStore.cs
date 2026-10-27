using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class VneidPendingStore : IVneidPendingStore
{
    private const string KeyPrefix = "vneid_pending:";

    // Same in-memory fallback as VerificationCodeService when Redis is offline
    private static readonly ConcurrentDictionary<string, (string Json, DateTime Expiry)> _inMemoryStore = new();
    // Counters and waits for the in-memory fallback; one lock keeps check-and-set atomic like Redis INCR / SET NX
    private static readonly Dictionary<string, (long Value, DateTime Expiry)> _inMemoryCounters = new();
    private static readonly object _counterLock = new();
    // Outlives any ticket (at most MaxEmailCodeSends extensions of Lifetime) so a counter never resets mid-ticket
    private static readonly TimeSpan CounterLifetime = TimeSpan.FromHours(2);

    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<VneidPendingStore> _logger;

    /// <summary>
    /// Creates the store, backed by Redis with an in-memory fallback.
    /// </summary>
    /// <param name="redis">Redis connection.</param>
    /// <param name="logger">Logger for Redis failures.</param>
    public VneidPendingStore(IConnectionMultiplexer redis, ILogger<VneidPendingStore> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    /// <summary>
    /// Stores a pending login and returns its random ticket.
    /// </summary>
    /// <param name="info">Verified VNeID identity waiting for an email.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The random ticket.</returns>
    public async Task<string> CreateAsync(VneidUserInfo info, CancellationToken cancellationToken = default)
    {
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        await WriteAsync(ticket, new VneidPendingLogin(info), VneidPendingLogin.Lifetime, cancellationToken);
        return ticket;
    }

    /// <summary>
    /// Reads a pending login from Redis, or from memory when Redis is offline.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The pending login, or null when unknown or expired.</returns>
    public async Task<VneidPendingLogin?> GetAsync(string ticket, CancellationToken cancellationToken = default)
    {
        string? json = null;
        if (_redis.IsConnected)
        {
            try
            {
                json = await _redis.GetDatabase().StringGetAsync(KeyPrefix + ticket);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis failed while reading a VNeID ticket. Checking in-memory store.");
            }
        }

        if (json == null && _inMemoryStore.TryGetValue(ticket, out var entry))
        {
            if (entry.Expiry > DateTime.UtcNow) json = entry.Json;
            else _inMemoryStore.TryRemove(ticket, out _);
        }

        return json == null ? null : JsonSerializer.Deserialize<VneidPendingLogin>(json);
    }

    /// <summary>
    /// Saves the pending login and restarts its lifetime.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="pending">Updated pending login data.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes when the login is saved.</returns>
    public Task ExtendAsync(string ticket, VneidPendingLogin pending, CancellationToken cancellationToken = default) =>
        WriteAsync(ticket, pending, VneidPendingLogin.Lifetime, cancellationToken);

    /// <summary>
    /// Atomically adds one to a per-ticket counter (Redis INCR, or a lock in memory).
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="counter">Counter name.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The counter value after the increment.</returns>
    public async Task<long> IncrementAsync(string ticket, string counter, CancellationToken cancellationToken = default)
    {
        var key = $"{KeyPrefix}{ticket}:{counter}";
        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var value = await db.StringIncrementAsync(key);
                if (value == 1) await db.KeyExpireAsync(key, CounterLifetime);
                return value;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis failed while counting a VNeID ticket. Falling back to in-memory store.");
            }
        }

        lock (_counterLock)
        {
            var now = DateTime.UtcNow;
            var value = _inMemoryCounters.TryGetValue(key, out var entry) && entry.Expiry > now ? entry.Value + 1 : 1;
            _inMemoryCounters[key] = (value, value == 1 ? now.Add(CounterLifetime) : entry.Expiry);
            return value;
        }
    }

    /// <summary>
    /// Atomically starts a per-ticket wait (Redis SET NX, or a lock in memory).
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="cooldown">Length of the wait.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>True when the wait was started, false when one is still running.</returns>
    public async Task<bool> TryStartCooldownAsync(string ticket, TimeSpan cooldown, CancellationToken cancellationToken = default)
    {
        var key = $"{KeyPrefix}{ticket}:cooldown";
        if (_redis.IsConnected)
        {
            try
            {
                return await _redis.GetDatabase().StringSetAsync(key, 1, cooldown, When.NotExists);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis failed while starting a VNeID wait. Falling back to in-memory store.");
            }
        }

        lock (_counterLock)
        {
            var now = DateTime.UtcNow;
            if (_inMemoryCounters.TryGetValue(key, out var entry) && entry.Expiry > now) return false;
            _inMemoryCounters[key] = (1, now.Add(cooldown));
            return true;
        }
    }

    /// <summary>
    /// Deletes a pending login with its counters and wait, in memory and in Redis.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes when the login is removed.</returns>
    public async Task RemoveAsync(string ticket, CancellationToken cancellationToken = default)
    {
        _inMemoryStore.TryRemove(ticket, out _);
        lock (_counterLock)
        {
            foreach (var key in _inMemoryCounters.Keys.Where(k => k.StartsWith(KeyPrefix + ticket + ":")).ToList())
            {
                _inMemoryCounters.Remove(key);
            }
        }
        if (!_redis.IsConnected) return;
        try
        {
            await _redis.GetDatabase().KeyDeleteAsync(
                new RedisKey[] { KeyPrefix + ticket, $"{KeyPrefix}{ticket}:attempts", $"{KeyPrefix}{ticket}:sends", $"{KeyPrefix}{ticket}:cooldown" });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis failed while removing a VNeID ticket.");
        }
    }

    /// <summary>
    /// Writes a pending login with an expiry to Redis, or to memory when Redis is offline.
    /// </summary>
    /// <param name="ticket">Pending login ticket.</param>
    /// <param name="pending">Pending login data.</param>
    /// <param name="expiry">Time to live.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task that completes when the login is written.</returns>
    private async Task WriteAsync(string ticket, VneidPendingLogin pending, TimeSpan expiry, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(pending);
        if (_redis.IsConnected)
        {
            try
            {
                await _redis.GetDatabase().StringSetAsync(KeyPrefix + ticket, json, expiry);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis failed while saving a VNeID ticket. Falling back to in-memory store.");
            }
        }

        _inMemoryStore[ticket] = (json, DateTime.UtcNow.Add(expiry));
    }
}
