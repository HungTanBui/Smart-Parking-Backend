using System.Collections.Concurrent;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;

/// <summary>
/// Cached payment snapshot collected for a parking lot across all time, used to accelerate repeated dashboard range queries.
/// </summary>
/// <param name="Payments">Completed revenue payment records attributed to the lot.</param>
/// <param name="AvailableYears">Distinct Vietnam calendar years having completed payments.</param>
/// <param name="AvailableMonths">Distinct Vietnam calendar months (<c>yyyy-MM</c>) having completed payments.</param>
public sealed record LotRevenueSnapshot(
    IReadOnlyList<LotPaymentRecord> Payments,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<string> AvailableMonths);

/// <summary>
/// Short-lived per-lot cache for collected lot revenue snapshots.
/// </summary>
public interface ILotRevenueSnapshotCache
{
    /// <summary>
    /// Attempts to retrieve a non-expired cached revenue snapshot for the specified parking lot.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot identifier.</param>
    /// <param name="snapshot">Cached snapshot if found and valid; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> if a valid cached snapshot was found; otherwise <c>false</c>.</returns>
    bool TryGet(Guid parkingLotId, out LotRevenueSnapshot snapshot);

    /// <summary>
    /// Stores or refreshes the cached revenue snapshot for the specified parking lot.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot identifier.</param>
    /// <param name="snapshot">Collected revenue snapshot to cache.</param>
    void Set(Guid parkingLotId, LotRevenueSnapshot snapshot);
}

/// <summary>
/// Thread-safe in-memory implementation of <see cref="ILotRevenueSnapshotCache"/> with configurable TTL (default 15 seconds).
/// </summary>
public sealed class InMemoryLotRevenueSnapshotCache : ILotRevenueSnapshotCache
{
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(15);
    private readonly TimeSpan _ttl;
    private readonly Func<DateTime> _utcNow;
    private readonly ConcurrentDictionary<Guid, (LotRevenueSnapshot Snapshot, DateTime ExpiresAtUtc)> _entries = new();

    /// <summary>
    /// Initializes a new instance of <see cref="InMemoryLotRevenueSnapshotCache"/>.
    /// </summary>
    /// <param name="ttl">Optional cache entry lifetime; defaults to 15 seconds.</param>
    /// <param name="utcNow">Optional UTC clock delegate for deterministic testing.</param>
    public InMemoryLotRevenueSnapshotCache(TimeSpan? ttl = null, Func<DateTime>? utcNow = null)
    {
        _ttl = ttl ?? DefaultTtl;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <inheritdoc/>
    public bool TryGet(Guid parkingLotId, out LotRevenueSnapshot snapshot)
    {
        if (_entries.TryGetValue(parkingLotId, out var entry) && entry.ExpiresAtUtc > _utcNow())
        {
            snapshot = entry.Snapshot;
            return true;
        }

        _entries.TryRemove(parkingLotId, out _);
        snapshot = default!;
        return false;
    }

    /// <inheritdoc/>
    public void Set(Guid parkingLotId, LotRevenueSnapshot snapshot)
    {
        _entries[parkingLotId] = (snapshot, _utcNow().Add(_ttl));
    }
}
