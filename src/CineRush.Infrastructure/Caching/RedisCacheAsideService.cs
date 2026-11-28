using System.Collections.Concurrent;
using System.Text.Json;
using CineRush.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace CineRush.Infrastructure.Caching;

public sealed class CacheMetricsTracker : ICacheMetricsTracker
{
    private long _hits;
    private long _misses;
    private long _stampedeCoalesced;

    public void RecordHit() => Interlocked.Increment(ref _hits);
    public void RecordMiss() => Interlocked.Increment(ref _misses);
    public void RecordStampedeCoalesced() => Interlocked.Increment(ref _stampedeCoalesced);

    public CacheStatsSnapshot GetSnapshot(bool redisConnected)
    {
        var hits = Volatile.Read(ref _hits);
        var misses = Volatile.Read(ref _misses);
        var coalesced = Volatile.Read(ref _stampedeCoalesced);
        var total = hits + misses;
        var hitRate = total == 0 ? 0d : Math.Round((double)hits / total * 100d, 2);
        return new CacheStatsSnapshot(hits, misses, coalesced, hitRate, redisConnected);
    }
}

/// <summary>
/// Redis/Valkey Cache-Aside with per-key SemaphoreSlim single-flight stampede protection,
/// +/-10% TTL jitter, O(1) versioned namespace invalidation, and graceful fallback when Redis is offline.
/// </summary>
public sealed class RedisCacheAsideService : ICacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IConnectionMultiplexer? _redis;
    private readonly ICacheMetricsTracker _metrics;
    private readonly ILogger<RedisCacheAsideService> _logger;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keyLocks = new(StringComparer.Ordinal);

    public RedisCacheAsideService(
        ICacheMetricsTracker metrics,
        ILogger<RedisCacheAsideService> logger,
        IConnectionMultiplexer? redis = null)
    {
        _metrics = metrics;
        _logger = logger;
        _redis = redis;
    }

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        // Fast path: attempt cache read without locking
        var (found, cached) = await TryGetAsync<T>(key);
        if (found)
        {
            _metrics.RecordHit();
            return cached!;
        }

        // Single-flight stampede protection: only ONE caller computes on a cold key
        var keyLock = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        var waited = !keyLock.Wait(0);
        if (waited)
        {
            await keyLock.WaitAsync(cancellationToken);
        }

        try
        {
            // Double-check cache after acquiring semaphore (winner likely populated it)
            if (waited)
            {
                var (recheckFound, recheckValue) = await TryGetAsync<T>(key);
                if (recheckFound)
                {
                    _metrics.RecordHit();
                    _metrics.RecordStampedeCoalesced();
                    return recheckValue!;
                }
            }

            _metrics.RecordMiss();
            var value = await factory(cancellationToken);

            var jitteredTtl = ApplyJitter(ttl);
            await TrySetAsync(key, value, jitteredTtl);
            return value;
        }
        finally
        {
            keyLock.Release();
            if (_keyLocks.Count > 2048)
            {
                _keyLocks.TryRemove(key, out _);
            }
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        if (_redis is null || !_redis.IsConnected)
            return;

        try
        {
            await _redis.GetDatabase().KeyDeleteAsync(key);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis KeyDelete failed for key {CacheKey}", key);
        }
    }

    public async Task<long> GetNamespaceVersionAsync(string namespaceName, CancellationToken cancellationToken = default)
    {
        if (_redis is null || !_redis.IsConnected)
            return 1;

        try
        {
            var val = await _redis.GetDatabase().StringGetAsync($"cinerush:ver:{namespaceName}");
            return val.HasValue && long.TryParse(val.ToString(), out var version) ? version : 1;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis version read failed for namespace {Namespace}", namespaceName);
            return 1;
        }
    }

    public async Task InvalidateNamespaceAsync(string namespaceName, CancellationToken cancellationToken = default)
    {
        if (_redis is null || !_redis.IsConnected)
            return;

        try
        {
            // O(1) invalidation: avoids blocking Redis with KEYS/SCAN
            await _redis.GetDatabase().StringIncrementAsync($"cinerush:ver:{namespaceName}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis version increment failed for namespace {Namespace}", namespaceName);
        }
    }

    public CacheStatsSnapshot GetStats() => _metrics.GetSnapshot(_redis?.IsConnected == true);

    private async Task<(bool Found, T? Value)> TryGetAsync<T>(string key)
    {
        if (_redis is null || !_redis.IsConnected)
            return (false, default);

        try
        {
            var raw = await _redis.GetDatabase().StringGetAsync(key);
            if (!raw.HasValue)
                return (false, default);

            var deserialized = JsonSerializer.Deserialize<T>(raw.ToString(), JsonOptions);
            return deserialized is not null ? (true, deserialized) : (false, default);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis GET failed for key {CacheKey}; falling back to database.", key);
            return (false, default);
        }
    }

    private async Task TrySetAsync<T>(string key, T value, TimeSpan ttl)
    {
        if (_redis is null || !_redis.IsConnected)
            return;

        try
        {
            var payload = JsonSerializer.Serialize(value, JsonOptions);
            await _redis.GetDatabase().StringSetAsync(key, payload, ttl);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis SET failed for key {CacheKey}; continuing without cache.", key);
        }
    }

    private static TimeSpan ApplyJitter(TimeSpan baseTtl)
    {
        if (baseTtl <= TimeSpan.FromSeconds(2))
            return baseTtl;

        var factor = 0.9 + (Random.Shared.NextDouble() * 0.2); // 0.90x .. 1.10x
        return TimeSpan.FromMilliseconds(baseTtl.TotalMilliseconds * factor);
    }
}
