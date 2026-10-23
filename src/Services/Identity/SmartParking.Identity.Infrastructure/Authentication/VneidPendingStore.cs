using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class VneidPendingStore : IVneidPendingStore
{
    // Fixed from creation: setting up an email must finish within this window
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private const string KeyPrefix = "vneid_pending:";

    // Same in-memory fallback as VerificationCodeService when Redis is offline
    private static readonly ConcurrentDictionary<string, (string Json, DateTime Expiry)> _inMemoryStore = new();

    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<VneidPendingStore> _logger;

    public VneidPendingStore(IConnectionMultiplexer redis, ILogger<VneidPendingStore> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task<string> CreateAsync(VneidUserInfo info, CancellationToken cancellationToken = default)
    {
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        await WriteAsync(ticket, new VneidPendingLogin(info), Lifetime, cancellationToken);
        return ticket;
    }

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

    public async Task UpdateAsync(string ticket, VneidPendingLogin pending, CancellationToken cancellationToken = default)
    {
        TimeSpan? remaining = null;
        if (_redis.IsConnected)
        {
            try
            {
                remaining = await _redis.GetDatabase().KeyTimeToLiveAsync(KeyPrefix + ticket);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis failed while reading a VNeID ticket lifetime.");
            }
        }
        if (remaining == null && _inMemoryStore.TryGetValue(ticket, out var entry))
        {
            remaining = entry.Expiry - DateTime.UtcNow;
        }

        // Keep the original expiry; an expired ticket is not brought back
        if (remaining is { } left && left > TimeSpan.Zero)
        {
            await WriteAsync(ticket, pending, left, cancellationToken);
        }
    }

    public async Task RemoveAsync(string ticket, CancellationToken cancellationToken = default)
    {
        _inMemoryStore.TryRemove(ticket, out _);
        if (!_redis.IsConnected) return;
        try
        {
            await _redis.GetDatabase().KeyDeleteAsync(KeyPrefix + ticket);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis failed while removing a VNeID ticket.");
        }
    }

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
