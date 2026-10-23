using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class VneidPendingStore : IVneidPendingStore
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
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

    public async Task<string> SaveAsync(VneidUserInfo info, CancellationToken cancellationToken = default)
    {
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var json = JsonSerializer.Serialize(info);

        if (_redis.IsConnected)
        {
            try
            {
                await _redis.GetDatabase().StringSetAsync(KeyPrefix + ticket, json, Lifetime);
                return ticket;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis failed while saving a VNeID ticket. Falling back to in-memory store.");
            }
        }

        _inMemoryStore[ticket] = (json, DateTime.UtcNow.Add(Lifetime));
        return ticket;
    }

    public async Task<VneidUserInfo?> TakeAsync(string ticket, CancellationToken cancellationToken = default)
    {
        string? json = null;

        if (_redis.IsConnected)
        {
            try
            {
                // Get-and-delete so a ticket can only be used once
                json = await _redis.GetDatabase().StringGetDeleteAsync(KeyPrefix + ticket);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis failed while reading a VNeID ticket. Checking in-memory store.");
            }
        }

        if (json == null && _inMemoryStore.TryRemove(ticket, out var entry) && entry.Expiry > DateTime.UtcNow)
        {
            json = entry.Json;
        }

        return json == null ? null : JsonSerializer.Deserialize<VneidUserInfo>(json);
    }
}
