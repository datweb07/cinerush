using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CineRush.Infrastructure.Bookings;

public sealed class SeatHoldSweeper : ISeatHoldSweeper
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IRealtimeSeatNotifier _notifier;
    private readonly ILogger<SeatHoldSweeper> _logger;

    public SeatHoldSweeper(
        CineRushDbContext db,
        IDateTimeProvider clock,
        IRealtimeSeatNotifier notifier,
        ILogger<SeatHoldSweeper> logger)
    {
        _db = db;
        _clock = clock;
        _notifier = notifier;
        _logger = logger;
    }

    public async Task<SweepResult> SweepExpiredHoldsAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        // 1. Find & release expired ShowtimeSeats (in bounded batches for low memory footprint on Render Free)
        var expiredSeats = await _db.ShowtimeSeats
            .Where(s => s.Status == ShowtimeSeatStatus.Held && s.HoldExpiresAt != null && s.HoldExpiresAt <= now)
            .OrderBy(s => s.HoldExpiresAt)
            .Take(200)
            .ToListAsync(cancellationToken);

        var releasedByShowtime = new Dictionary<Guid, List<SeatStateChangedEvent>>();
        var affectedUsers = new HashSet<Guid>();

        foreach (var seat in expiredSeats)
        {
            var previousHolder = seat.HeldByUserId;
            if (!seat.ReleaseIfExpired(now))
                continue;

            if (previousHolder.HasValue)
                affectedUsers.Add(previousHolder.Value);

            if (!releasedByShowtime.TryGetValue(seat.ShowtimeId, out var list))
            {
                list = new List<SeatStateChangedEvent>();
                releasedByShowtime[seat.ShowtimeId] = list;
            }

            list.Add(new SeatStateChangedEvent(
                seat.Id,
                ShowtimeSeatStatus.Available,
                null,
                null,
                "HoldExpired"));
        }

        // 2. Expire overdue Pending bookings
        var expiredBookings = await _db.Bookings
            .Where(b => b.Status == BookingStatus.Pending && b.ExpiresAt <= now)
            .Take(200)
            .ToListAsync(cancellationToken);

        foreach (var booking in expiredBookings)
        {
            booking.Expire(now);
            affectedUsers.Add(booking.UserId);
        }

        if (expiredSeats.Count > 0 || expiredBookings.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        // 3. Clean expired UniqueConstraint lock rows & expired idempotency records
        await _db.ActiveSeatHolds
            .Where(h => h.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);

        var cleanedIdempotency = await _db.IdempotencyRecords
            .Where(r => r.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);

        // 4. Broadcast realtime release notifications to connected seat map viewers
        foreach (var (showtimeId, changes) in releasedByShowtime)
        {
            try
            {
                await _notifier.NotifySeatsChangedAsync(showtimeId, changes, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to broadcast expired seat release for Showtime {ShowtimeId}", showtimeId);
            }
        }

        foreach (var userId in affectedUsers)
        {
            try
            {
                await _notifier.NotifyUserBookingAsync(
                    userId,
                    new BookingRealtimeNotification(
                        Guid.Empty,
                        string.Empty,
                        "SeatHoldExpired",
                        "One or more of your temporary seat holds expired and were released.",
                        now),
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to notify user {UserId} of hold expiration", userId);
            }
        }

        if (expiredSeats.Count > 0 || expiredBookings.Count > 0 || cleanedIdempotency > 0)
        {
            _logger.LogInformation(
                "SeatHoldSweeper released {Seats} seat(s), expired {Bookings} booking(s), cleaned {Idem} idempotency record(s).",
                expiredSeats.Count, expiredBookings.Count, cleanedIdempotency);
        }

        return new SweepResult(expiredSeats.Count, expiredBookings.Count, cleanedIdempotency);
    }
}

/// <summary>
/// Periodic sweeper that runs immediately after cold start (2s delay) and every N seconds thereafter.
/// Combined with lazy expiry checks on reads/writes, guarantees zero stuck seats across Render Free sleep cycles.
/// </summary>
public sealed class SeatHoldSweeperHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BookingOptions _options;
    private readonly ILogger<SeatHoldSweeperHostedService> _logger;

    public SeatHoldSweeperHostedService(
        IServiceScopeFactory scopeFactory,
        IOptions<BookingOptions> options,
        ILogger<SeatHoldSweeperHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(_options.SweeperIntervalSeconds, 5, 300));
        _logger.LogInformation("SeatHoldSweeperHostedService started (interval={IntervalSeconds}s).", interval.TotalSeconds);

        // Short startup delay so migrations/seeder finish first, then immediate cold-start catch-up sweep
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<ISeatHoldSweeper>();
                await sweeper.SweepExpiredHoldsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error during SeatHoldSweeper cycle.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
