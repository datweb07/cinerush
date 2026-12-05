using CineRush.Application.Common.Interfaces;
using CineRush.Application.Common.Security;
using CineRush.Application.Loyalty;
using CineRush.Application.Notifications;
using CineRush.Application.Watchlist;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.External;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CineRush.Infrastructure.BackgroundJobs;

/// <summary>
/// Cold-start-safe, idempotent periodic maintenance worker suitable for Render Free tier:
/// 1) Auto-transitions ComingSoon -> NowShowing & notifies watchers
/// 2) Sends 2-hour showtime reminders (deduplicated via DB notifications)
/// 3) Cleans up expired refresh tokens & old idempotency records
/// 4) Backfills loyalty points for any confirmed booking that missed awarding
/// </summary>
public sealed class CinemaMaintenanceHostedService : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CinemaMaintenanceHostedService> _logger;

    public CinemaMaintenanceHostedService(
        IServiceScopeFactory scopeFactory,
        ILogger<CinemaMaintenanceHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunMaintenancePassAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Periodic cinema maintenance pass encountered a non-fatal error.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task RunMaintenancePassAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        var watchlist = scope.ServiceProvider.GetRequiredService<IWatchlistService>();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();
        var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();
        var loyalty = scope.ServiceProvider.GetRequiredService<ILoyaltyService>();

        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        // 1. Auto-transition ComingSoon -> NowShowing
        var releasingMovies = await db.Movies
            .Where(m => m.Status == MovieStatus.ComingSoon && m.ReleaseDate <= today)
            .ToListAsync(ct);

        if (releasingMovies.Count > 0)
        {
            foreach (var movie in releasingMovies)
            {
                movie.UpdateDetails(
                    movie.Title, movie.Synopsis, movie.Director, movie.CastList,
                    movie.DurationMinutes, movie.ReleaseDate, MovieStatus.NowShowing, movie.RatingLabel, now);
            }

            await db.SaveChangesAsync(ct);
            await cache.InvalidateNamespaceAsync("movies", ct);

            foreach (var movie in releasingMovies)
            {
                await watchlist.NotifyWatchersOnReleaseAsync(movie.Id, ct);
            }

            _logger.LogInformation("Auto-transitioned {Count} ComingSoon movies to NowShowing.", releasingMovies.Count);
        }

        // 2. 2-hour Showtime Reminder (window: 90m..150m from now)
        var reminderStart = now.AddMinutes(90);
        var reminderEnd = now.AddMinutes(150);

        var upcomingBookings = await db.Bookings.AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(b => b.ShowtimeSeats).ThenInclude(ss => ss.Seat)
            .Where(b => b.Status == BookingStatus.Confirmed &&
                        b.Showtime.StartsAt >= reminderStart &&
                        b.Showtime.StartsAt <= reminderEnd)
            .Take(50)
            .ToListAsync(ct);

        foreach (var b in upcomingBookings)
        {
            var reminderLink = $"/Bookings/Confirmation/{b.Id}";
            var alreadyReminded = await db.Notifications.AsNoTracking()
                .AnyAsync(n => n.UserId == b.UserId && n.Type == "ShowtimeReminder2h" && n.LinkUrl == reminderLink, ct);

            if (alreadyReminded)
                continue;

            var seatCodes = string.Join(", ", b.ShowtimeSeats.Select(ss => ss.Seat.SeatCode).OrderBy(c => c));
            await notifications.CreateAsync(
                b.UserId,
                "ShowtimeReminder2h",
                $"Sắp chiếu: {b.Showtime.Movie.Title}",
                $"Suất chiếu lúc {b.Showtime.StartsAt.ToLocalTime():HH:mm} tại {b.Showtime.Auditorium.Cinema.Name} (Ghế {seatCodes}) sắp bắt đầu!",
                reminderLink,
                ct);

            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == b.UserId, ct);
            if (user is not null && !string.IsNullOrWhiteSpace(user.Email))
            {
                try
                {
                    var html = EmailTemplateBuilder.BuildShowtimeReminder2h(
                        user.FullName, b.BookingCode, b.Showtime.Movie.Title,
                        b.Showtime.Auditorium.Cinema.Name, b.Showtime.Auditorium.Name,
                        b.Showtime.StartsAt, seatCodes);
                    await emailService.SendTransactionalEmailAsync(user.Email, user.FullName, $"[CineRush] Nhắc lịch xem phim {b.Showtime.Movie.Title}", html, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Reminder email failed for {MaskedEmail}", PiiMasker.MaskEmail(user.Email));
                }
            }
        }

        // 3. Cleanup expired refresh tokens (>30d) & old idempotency records (>7d)
        var tokenCutoff = now.AddDays(-30);
        await db.RefreshTokens
            .Where(t => (t.RevokedAt != null && t.RevokedAt < tokenCutoff) || t.ExpiresAt < tokenCutoff)
            .ExecuteDeleteAsync(ct);

        var idempCutoff = now.AddDays(-7);
        await db.IdempotencyRecords
            .Where(r => r.CreatedAt < idempCutoff)
            .ExecuteDeleteAsync(ct);

        // 4. Backfill missing loyalty points for confirmed bookings in last 24h
        var recentCutoff = now.AddHours(-24);
        var recentConfirmed = await db.Bookings.AsNoTracking()
            .Where(b => b.Status == BookingStatus.Confirmed && b.ConfirmedAt >= recentCutoff && b.TotalAmount > 0)
            .Select(b => new { b.Id, b.UserId, b.TotalAmount, b.BookingCode })
            .Take(50)
            .ToListAsync(ct);

        foreach (var b in recentConfirmed)
        {
            await loyalty.AwardBookingPointsAsync(b.UserId, b.Id, b.TotalAmount, b.BookingCode, ct);
        }
    }
}
