using System.Data;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using StackExchange.Redis;

namespace CineRush.Infrastructure.Bookings.Strategies;

/// <summary>
/// Strategy 1 (Default): Optimistic Concurrency using PostgreSQL system column 'xmin'.
/// </summary>
public sealed class OptimisticSeatHoldStrategy : ISeatHoldStrategy
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly BookingOptions _options;

    public OptimisticSeatHoldStrategy(CineRushDbContext db, IDateTimeProvider clock, IOptions<BookingOptions> options)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
    }

    public SeatLockStrategy Strategy => SeatLockStrategy.OptimisticConcurrency;

    public async Task<HoldSeatsResponse> HoldSeatsAsync(
        Guid showtimeId,
        IReadOnlyList<Guid> orderedSeatIds,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var holdDuration = TimeSpan.FromMinutes(_options.HoldDurationMinutes);

        var seats = await _db.ShowtimeSeats
            .Where(s => s.ShowtimeId == showtimeId && orderedSeatIds.Contains(s.Id))
            .OrderBy(s => s.Id)
            .ToListAsync(cancellationToken);

        if (seats.Count != orderedSeatIds.Count)
            throw new DomainException("SEAT_NOT_FOUND", "One or more requested seats were not found for this showtime.");

        foreach (var seat in seats)
        {
            seat.Hold(userId, now, holdDuration);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException(
                "SEAT_CONCURRENCY_CONFLICT",
                "One or more seats were just reserved by another customer. Please pick another seat.");
        }

        return new HoldSeatsResponse(
            showtimeId,
            seats.Select(s => s.Id).ToArray(),
            now.Add(holdDuration),
            seats.Sum(s => s.Price),
            Strategy.ToString());
    }
}

/// <summary>
/// Strategy 2: Pessimistic Row-Level Lock using PostgreSQL 'SELECT ... ORDER BY id FOR UPDATE'.
/// Sorting IDs deterministically prevents circular deadlocks on multi-seat holds.
/// </summary>
public sealed class PessimisticSeatHoldStrategy : ISeatHoldStrategy
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly BookingOptions _options;

    public PessimisticSeatHoldStrategy(CineRushDbContext db, IDateTimeProvider clock, IOptions<BookingOptions> options)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
    }

    public SeatLockStrategy Strategy => SeatLockStrategy.PessimisticLock;

    public async Task<HoldSeatsResponse> HoldSeatsAsync(
        Guid showtimeId,
        IReadOnlyList<Guid> orderedSeatIds,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var holdDuration = TimeSpan.FromMinutes(_options.HoldDurationMinutes);
        var seatIdArray = orderedSeatIds.ToArray();
        var executionStrategy = _db.Database.CreateExecutionStrategy();

        return await executionStrategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var now = _clock.UtcNow;

            var seats = await _db.ShowtimeSeats
                .FromSqlInterpolated(
                    $"SELECT *, xmin FROM showtime_seats WHERE showtime_id = {showtimeId} AND id = ANY({seatIdArray}) ORDER BY id FOR UPDATE")
                .ToListAsync(cancellationToken);

            if (seats.Count != orderedSeatIds.Count)
                throw new DomainException("SEAT_NOT_FOUND", "One or more requested seats were not found for this showtime.");

            foreach (var seat in seats)
            {
                seat.Hold(userId, now, holdDuration);
            }

            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new HoldSeatsResponse(
                showtimeId,
                seats.Select(s => s.Id).ToArray(),
                now.Add(holdDuration),
                seats.Sum(s => s.Price),
                Strategy.ToString());
        });
    }
}

/// <summary>
/// Strategy 3: Unique Constraint Enforcement using dedicated 'active_seat_holds' PK (SQLSTATE 23505).
/// </summary>
public sealed class UniqueConstraintSeatHoldStrategy : ISeatHoldStrategy
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly BookingOptions _options;

    public UniqueConstraintSeatHoldStrategy(CineRushDbContext db, IDateTimeProvider clock, IOptions<BookingOptions> options)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
    }

    public SeatLockStrategy Strategy => SeatLockStrategy.UniqueConstraint;

    public async Task<HoldSeatsResponse> HoldSeatsAsync(
        Guid showtimeId,
        IReadOnlyList<Guid> orderedSeatIds,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var holdDuration = TimeSpan.FromMinutes(_options.HoldDurationMinutes);
        var executionStrategy = _db.Database.CreateExecutionStrategy();

        return await executionStrategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var now = _clock.UtcNow;
            var expiresAt = now.Add(holdDuration);

            // Purge expired holds or previous holds owned by the same user
            await _db.ActiveSeatHolds
                .Where(h => orderedSeatIds.Contains(h.ShowtimeSeatId) && (h.ExpiresAt <= now || h.UserId == userId))
                .ExecuteDeleteAsync(cancellationToken);

            // Step 1: Acquire mutual exclusion via PRIMARY KEY (showtime_seat_id) -> SQLSTATE 23505 on race losers
            foreach (var seatId in orderedSeatIds)
            {
                _db.ActiveSeatHolds.Add(new ActiveSeatHold(seatId, userId, expiresAt, now));
            }

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                throw new DomainException(
                    "SEAT_CONCURRENCY_CONFLICT",
                    "Seat is already held by another customer (unique constraint conflict).");
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
            {
                throw new DomainException("SEAT_NOT_FOUND", "One or more requested seats were not found.");
            }

            // Step 2: Only the winning transaction updates ShowtimeSeats and commits
            var seats = await _db.ShowtimeSeats
                .Where(s => s.ShowtimeId == showtimeId && orderedSeatIds.Contains(s.Id))
                .OrderBy(s => s.Id)
                .ToListAsync(cancellationToken);

            if (seats.Count != orderedSeatIds.Count)
                throw new DomainException("SEAT_NOT_FOUND", "One or more requested seats were not found for this showtime.");

            foreach (var seat in seats)
            {
                seat.Hold(userId, now, holdDuration);
            }

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new DomainException(
                    "SEAT_CONCURRENCY_CONFLICT",
                    "Seat state changed concurrently. Please try again.");
            }

            return new HoldSeatsResponse(
                showtimeId,
                seats.Select(s => s.Id).ToArray(),
                expiresAt,
                seats.Sum(s => s.Price),
                Strategy.ToString());
        });
    }
}

/// <summary>
/// Strategy 4: Redis/Valkey Distributed Lock (SET NX PX + atomic Lua compare-and-delete release),
/// backed by durable PostgreSQL state so cache eviction never loses booking truth.
/// </summary>
public sealed class RedisLockSeatHoldStrategy : ISeatHoldStrategy
{
    private const string ReleaseLockLuaScript =
        "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";

    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly BookingOptions _options;
    private readonly IConnectionMultiplexer? _redis;

    public RedisLockSeatHoldStrategy(
        CineRushDbContext db,
        IDateTimeProvider clock,
        IOptions<BookingOptions> options,
        IConnectionMultiplexer? redis = null)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
        _redis = redis;
    }

    public SeatLockStrategy Strategy => SeatLockStrategy.RedisDistributedLock;

    public async Task<HoldSeatsResponse> HoldSeatsAsync(
        Guid showtimeId,
        IReadOnlyList<Guid> orderedSeatIds,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (_redis is null || !_redis.IsConnected)
        {
            throw new DomainException(
                "REDIS_UNAVAILABLE",
                "Redis/Valkey is not connected. Switch to a database-backed lock strategy or start Valkey.");
        }

        var redisDb = _redis.GetDatabase();
        var lockToken = $"{userId}:{Guid.NewGuid():N}";
        var lockTtl = TimeSpan.FromSeconds(5);
        var acquiredKeys = new List<RedisKey>(orderedSeatIds.Count);

        try
        {
            // Acquire locks in sorted order to prevent deadlocks
            foreach (var seatId in orderedSeatIds)
            {
                RedisKey key = $"lock:seat:{seatId:N}";
                var acquired = await redisDb.StringSetAsync(key, lockToken, lockTtl, When.NotExists);
                if (!acquired)
                {
                    throw new DomainException(
                        "SEAT_CONCURRENCY_CONFLICT",
                        "One or more seats are currently being locked by another request.");
                }
                acquiredKeys.Add(key);
            }

            var now = _clock.UtcNow;
            var holdDuration = TimeSpan.FromMinutes(_options.HoldDurationMinutes);

            var seats = await _db.ShowtimeSeats
                .Where(s => s.ShowtimeId == showtimeId && orderedSeatIds.Contains(s.Id))
                .OrderBy(s => s.Id)
                .ToListAsync(cancellationToken);

            if (seats.Count != orderedSeatIds.Count)
                throw new DomainException("SEAT_NOT_FOUND", "One or more requested seats were not found for this showtime.");

            foreach (var seat in seats)
            {
                seat.Hold(userId, now, holdDuration);
            }

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new DomainException(
                    "SEAT_CONCURRENCY_CONFLICT",
                    "Seat state changed concurrently. Please choose another seat.");
            }

            return new HoldSeatsResponse(
                showtimeId,
                seats.Select(s => s.Id).ToArray(),
                now.Add(holdDuration),
                seats.Sum(s => s.Price),
                Strategy.ToString());
        }
        finally
        {
            foreach (var key in acquiredKeys)
            {
                try
                {
                    await redisDb.ScriptEvaluateAsync(
                        ReleaseLockLuaScript,
                        [key],
                        [lockToken]);
                }
                catch
                {
                    // Lock TTL (5s) guarantees self-healing even if Redis blips during release
                }
            }
        }
    }
}
