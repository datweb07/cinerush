namespace CineRush.Application.Common.Interfaces;

public sealed record CacheStatsSnapshot(
    long Hits,
    long Misses,
    long StampedeCoalesced,
    double HitRatePercent,
    bool RedisConnected);

public interface ICacheMetricsTracker
{
    void RecordHit();
    void RecordMiss();
    void RecordStampedeCoalesced();
    CacheStatsSnapshot GetSnapshot(bool redisConnected);
}

/// <summary>
/// Cache-aside abstraction with single-flight stampede protection and O(1) versioned namespace invalidation.
/// Falls back transparently to the source factory if Redis/Valkey is unavailable.
/// </summary>
public interface ICacheService
{
    Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan ttl,
        CancellationToken cancellationToken = default);

    Task RemoveAsync(string key, CancellationToken cancellationToken = default);

    Task<long> GetNamespaceVersionAsync(string namespaceName, CancellationToken cancellationToken = default);

    Task InvalidateNamespaceAsync(string namespaceName, CancellationToken cancellationToken = default);

    CacheStatsSnapshot GetStats();
}
