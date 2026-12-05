using System.Globalization;
using System.Text;
using CineRush.Application.Admin;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Constants;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Identity;
using CineRush.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Admin;

public sealed class AdminOperationsService : IAdminOperationsService
{
    private readonly CineRushDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IDateTimeProvider _clock;
    private readonly ICacheService _cache;

    public AdminOperationsService(
        CineRushDbContext db,
        UserManager<ApplicationUser> userManager,
        IDateTimeProvider clock,
        ICacheService cache)
    {
        _db = db;
        _userManager = userManager;
        _clock = clock;
        _cache = cache;
    }

    public async Task<AdminEnhancedDashboardDto> GetEnhancedDashboardAsync(
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var end = toDate ?? today;
        var start = fromDate ?? end.AddDays(-13);
        if (start > end)
            (start, end) = (end, start);

        var spanDays = Math.Clamp(end.DayNumber - start.DayNumber + 1, 1, 90);
        start = end.AddDays(-(spanDays - 1));

        var periodStartUtc = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var periodEndUtc = new DateTimeOffset(end.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var prevStartUtc = periodStartUtc.AddDays(-spanDays);

        var allWindowBookings = await _db.Bookings.AsNoTracking()
            .Where(b => b.CreatedAt >= prevStartUtc && b.CreatedAt < periodEndUtc)
            .Select(b => new
            {
                b.Id,
                b.Status,
                b.TotalAmount,
                b.CreatedAt,
                ConfirmedAt = b.ConfirmedAt ?? b.CreatedAt,
                MovieTitle = b.Showtime.Movie.Title,
                CinemaName = b.Showtime.Auditorium.Cinema.Name,
                ShowtimeHour = b.Showtime.StartsAt.Hour,
                TicketCount = b.Tickets.Count
            })
            .ToListAsync(cancellationToken);

        var currentBookings = allWindowBookings.Where(b => b.CreatedAt >= periodStartUtc).ToArray();
        var currentConfirmed = currentBookings.Where(b => b.Status == BookingStatus.Confirmed).ToArray();
        var prevConfirmed = allWindowBookings
            .Where(b => b.CreatedAt < periodStartUtc && b.Status == BookingStatus.Confirmed)
            .ToArray();

        var periodRevenue = currentConfirmed.Sum(b => b.TotalAmount);
        var prevRevenue = prevConfirmed.Sum(b => b.TotalAmount);
        var growthPct = prevRevenue <= 0
            ? (periodRevenue > 0 ? 100d : 0d)
            : Math.Round((double)((periodRevenue - prevRevenue) / prevRevenue) * 100d, 1);

        var revenueByDay = Enumerable.Range(0, spanDays)
            .Select(offset => start.AddDays(offset))
            .Select(day =>
            {
                var dayMatches = currentConfirmed.Where(b => DateOnly.FromDateTime(b.ConfirmedAt.UtcDateTime) == day).ToArray();
                return new DailyRevenuePointDto(
                    day.ToString("dd/MM"),
                    dayMatches.Sum(b => b.TotalAmount),
                    dayMatches.Length);
            })
            .ToArray();

        var topMovies = currentConfirmed
            .GroupBy(b => b.MovieTitle)
            .Select(g => new MovieRevenuePointDto(g.Key, g.Sum(x => x.TotalAmount), g.Sum(x => x.TicketCount)))
            .OrderByDescending(x => x.Revenue)
            .Take(8)
            .ToArray();

        var topCinemas = currentConfirmed
            .GroupBy(b => b.CinemaName)
            .Select(g => new CinemaRevenuePointDto(g.Key, g.Sum(x => x.TotalAmount), g.Sum(x => x.TicketCount)))
            .OrderByDescending(x => x.Revenue)
            .Take(6)
            .ToArray();

        var peakHours = currentConfirmed
            .GroupBy(b => b.ShowtimeHour)
            .Select(g => new PeakHourPointDto(g.Key, $"{g.Key:00}:00", g.Count(), g.Sum(x => x.TicketCount)))
            .OrderByDescending(x => x.TicketsSold)
            .Take(8)
            .ToArray();

        var statusBreakdown = Enum.GetValues<BookingStatus>()
            .Select(st =>
            {
                var matches = currentBookings.Where(b => b.Status == st).ToArray();
                var label = st switch
                {
                    BookingStatus.Confirmed => "Đã xác nhận",
                    BookingStatus.Pending => "Chờ thanh toán",
                    BookingStatus.Cancelled => "Đã hủy",
                    BookingStatus.Expired => "Hết hạn",
                    _ => st.ToString()
                };
                return new BookingStatusCountDto(st, label, matches.Length, matches.Sum(x => x.TotalAmount));
            })
            .ToArray();

        var showtimeStats = await _db.Showtimes.AsNoTracking()
            .Where(s => s.Status == ShowtimeStatus.Scheduled)
            .OrderBy(s => s.StartsAt)
            .Take(12)
            .Select(s => new
            {
                MovieTitle = s.Movie.Title,
                s.StartsAt,
                SoldSeats = s.ShowtimeSeats.Count(ss => ss.Status == ShowtimeSeatStatus.Sold),
                TotalSeats = s.ShowtimeSeats.Count
            })
            .ToListAsync(cancellationToken);

        var occupancyPoints = showtimeStats.Select(s =>
        {
            var pct = s.TotalSeats == 0 ? 0d : Math.Round((double)s.SoldSeats / s.TotalSeats * 100d, 1);
            var shortTitle = s.MovieTitle.Length > 18 ? s.MovieTitle[..18] + "…" : s.MovieTitle;
            return new ShowtimeOccupancyPointDto($"{shortTitle} ({s.StartsAt:dd/MM HH:mm})", s.SoldSeats, s.TotalSeats, pct);
        }).ToArray();

        var avgOccupancy = occupancyPoints.Length == 0
            ? 0d
            : Math.Round(occupancyPoints.Average(x => x.OccupancyPercent), 1);

        var activeMoviesCount = await _db.Movies.AsNoTracking()
            .CountAsync(m => m.Status == MovieStatus.NowShowing, cancellationToken);
        var totalUsersCount = await _db.Users.AsNoTracking().CountAsync(cancellationToken);

        return new AdminEnhancedDashboardDto(
            start,
            end,
            periodRevenue,
            prevRevenue,
            growthPct,
            currentConfirmed.Length,
            prevConfirmed.Length,
            currentConfirmed.Sum(b => b.TicketCount),
            avgOccupancy,
            activeMoviesCount,
            totalUsersCount,
            revenueByDay,
            topMovies,
            topCinemas,
            peakHours,
            statusBreakdown,
            occupancyPoints);
    }

    public async Task<AdminMovieEditDto> GetMovieForEditAsync(Guid movieId, CancellationToken cancellationToken = default)
    {
        var m = await _db.Movies.AsNoTracking()
            .Include(x => x.MovieGenres)
            .FirstOrDefaultAsync(x => x.Id == movieId, cancellationToken)
            ?? throw new DomainException("MOVIE_NOT_FOUND", "Không tìm thấy phim.");

        return new AdminMovieEditDto(
            m.Id,
            m.Title,
            m.Slug,
            m.Synopsis,
            m.Director,
            m.CastList,
            m.DurationMinutes,
            m.ReleaseDate,
            m.Status,
            m.RatingLabel,
            m.PosterUrl,
            m.BackdropUrl,
            m.TrailerUrl,
            m.Language,
            m.Format,
            m.IsFeatured,
            m.MovieGenres.Select(mg => mg.GenreId).ToArray());
    }

    public async Task UpdateMovieFullAsync(
        Guid movieId,
        AdminMovieFullUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        var movie = await _db.Movies
            .Include(m => m.MovieGenres)
            .FirstOrDefaultAsync(m => m.Id == movieId, cancellationToken)
            ?? throw new DomainException("MOVIE_NOT_FOUND", "Không tìm thấy phim.");

        var normalizedSlug = request.Slug.Trim().ToLowerInvariant();
        if (await _db.Movies.AnyAsync(m => m.Id != movieId && m.Slug == normalizedSlug, cancellationToken))
            throw new DomainException("MOVIE_SLUG_ALREADY_EXISTS", $"Slug '{normalizedSlug}' đã tồn tại.");

        var now = _clock.UtcNow;
        movie.UpdateDetails(
            request.Title,
            request.Synopsis ?? string.Empty,
            request.Director,
            request.CastList ?? string.Empty,
            request.DurationMinutes,
            request.ReleaseDate,
            request.Status,
            request.RatingLabel,
            now);

        movie.UpdateMediaAndMetadata(
            request.BackdropUrl,
            request.TrailerUrl,
            request.Language,
            request.Format,
            request.IsFeatured,
            now);

        movie.MovieGenres.Clear();
        if (request.GenreIds is { Count: > 0 })
        {
            var validIds = await _db.Genres.AsNoTracking()
                .Where(g => request.GenreIds.Contains(g.Id))
                .Select(g => g.Id)
                .ToListAsync(cancellationToken);

            foreach (var gid in validIds.Distinct())
            {
                movie.MovieGenres.Add(new MovieGenre(movie.Id, gid));
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateNamespaceAsync("movies", cancellationToken);
    }

    public async Task<IReadOnlyCollection<PricingRuleDto>> GetPricingRulesAsync(CancellationToken cancellationToken = default)
    {
        return await _db.PricingRules.AsNoTracking()
            .OrderByDescending(r => r.Priority)
            .ThenBy(r => r.Name)
            .Select(r => new PricingRuleDto(
                r.Id, r.Name, r.WeekendOnly, r.StartHour, r.EndHour, r.Multiplier, r.FlatAdjustment, r.Priority, r.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<PricingRuleDto> CreatePricingRuleAsync(
        CreatePricingRuleRequest request,
        CancellationToken cancellationToken = default)
    {
        var rule = new PricingRule(
            request.Name,
            request.WeekendOnly,
            request.StartHour,
            request.EndHour,
            request.Multiplier,
            request.FlatAdjustment,
            request.Priority,
            isActive: true);

        _db.PricingRules.Add(rule);
        await _db.SaveChangesAsync(cancellationToken);

        return new PricingRuleDto(
            rule.Id, rule.Name, rule.WeekendOnly, rule.StartHour, rule.EndHour, rule.Multiplier, rule.FlatAdjustment, rule.Priority, rule.IsActive);
    }

    public async Task<PricingRuleDto> TogglePricingRuleAsync(Guid ruleId, CancellationToken cancellationToken = default)
    {
        var rule = await _db.PricingRules.FirstOrDefaultAsync(r => r.Id == ruleId, cancellationToken)
            ?? throw new DomainException("PRICING_RULE_NOT_FOUND", "Không tìm thấy quy tắc giá.");

        rule.SetActive(!rule.IsActive, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);

        return new PricingRuleDto(
            rule.Id, rule.Name, rule.WeekendOnly, rule.StartHour, rule.EndHour, rule.Multiplier, rule.FlatAdjustment, rule.Priority, rule.IsActive);
    }

    public async Task DeletePricingRuleAsync(Guid ruleId, CancellationToken cancellationToken = default)
    {
        var rule = await _db.PricingRules.FirstOrDefaultAsync(r => r.Id == ruleId, cancellationToken)
            ?? throw new DomainException("PRICING_RULE_NOT_FOUND", "Không tìm thấy quy tắc giá.");

        _db.PricingRules.Remove(rule);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<BulkCreateShowtimesResult> BulkCreateShowtimesAsync(
        BulkCreateShowtimesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.EndDate < request.StartDate)
            throw new DomainException("BULK_DATE_RANGE_INVALID", "Ngày kết thúc phải sau hoặc bằng ngày bắt đầu.");
        if (request.EndDate.DayNumber - request.StartDate.DayNumber > 30)
            throw new DomainException("BULK_DATE_RANGE_TOO_LARGE", "Chỉ hỗ trợ tạo hàng loạt tối đa 31 ngày mỗi lần.");
        if (request.TimeSlots is null || request.TimeSlots.Count == 0)
            throw new DomainException("BULK_TIMESLOTS_REQUIRED", "Vui lòng chọn ít nhất 1 khung giờ chiếu.");

        var parsedTimes = new List<TimeOnly>();
        foreach (var raw in request.TimeSlots)
        {
            if (TimeOnly.TryParseExact(raw.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                parsedTimes.Add(t);
        }

        if (parsedTimes.Count == 0)
            throw new DomainException("BULK_TIMESLOTS_INVALID", "Khung giờ chiếu không đúng định dạng HH:mm.");

        var movie = await _db.Movies.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == request.MovieId, cancellationToken)
            ?? throw new DomainException("MOVIE_NOT_FOUND", "Không tìm thấy phim.");

        var auditorium = await _db.Auditoriums.AsNoTracking()
            .Include(a => a.Cinema)
            .Include(a => a.Seats)
            .FirstOrDefaultAsync(a => a.Id == request.AuditoriumId, cancellationToken)
            ?? throw new DomainException("AUDITORIUM_NOT_FOUND", "Không tìm thấy phòng chiếu.");

        var activeSeats = auditorium.Seats.Where(s => s.IsActive).ToArray();
        if (activeSeats.Length == 0)
            throw new DomainException("AUDITORIUM_NO_ACTIVE_SEATS", "Phòng chiếu chưa có ghế hoạt động.");

        var pricingRules = request.ApplyPricingRules
            ? await _db.PricingRules.AsNoTracking().Where(r => r.IsActive).OrderByDescending(r => r.Priority).ToListAsync(cancellationToken)
            : [];

        var rangeStartUtc = new DateTimeOffset(request.StartDate.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
        var rangeEndUtc = new DateTimeOffset(request.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();

        var existingIntervals = await _db.Showtimes.AsNoTracking()
            .Where(s => s.AuditoriumId == auditorium.Id
                        && s.Status == ShowtimeStatus.Scheduled
                        && s.EndsAt > rangeStartUtc
                        && s.StartsAt < rangeEndUtc)
            .Select(s => new { s.StartsAt, s.EndsAt })
            .ToListAsync(cancellationToken);

        var createdDtos = new List<AdminShowtimeDto>();
        var skippedOverlap = 0;

        for (var day = request.StartDate; day <= request.EndDate; day = day.AddDays(1))
        {
            foreach (var time in parsedTimes.Distinct().Order())
            {
                var localStartsAt = new DateTimeOffset(day.ToDateTime(time), TimeSpan.FromHours(7));
                var startsAtUtc = localStartsAt.ToUniversalTime();
                var endsAtUtc = startsAtUtc.AddMinutes(movie.DurationMinutes + 15);

                var overlaps = existingIntervals.Any(e => startsAtUtc < e.EndsAt && endsAtUtc > e.StartsAt);
                if (overlaps)
                {
                    skippedOverlap++;
                    continue;
                }

                var effectiveBasePrice = request.BasePrice;
                var matchedRule = pricingRules.FirstOrDefault(r => r.AppliesTo(localStartsAt));
                if (matchedRule is not null)
                {
                    effectiveBasePrice = matchedRule.CalculateAdjustedPrice(request.BasePrice);
                }

                var showtime = new Showtime(movie.Id, auditorium.Id, startsAtUtc, endsAtUtc, effectiveBasePrice);
                _db.Showtimes.Add(showtime);

                foreach (var seat in activeSeats)
                {
                    _db.ShowtimeSeats.Add(new ShowtimeSeat(showtime.Id, seat.Id, showtime.CalculateSeatPrice(seat.SeatType)));
                }

                existingIntervals.Add(new { StartsAt = startsAtUtc, EndsAt = endsAtUtc });
                createdDtos.Add(new AdminShowtimeDto(
                    showtime.Id,
                    movie.Id,
                    movie.Title,
                    auditorium.Cinema.Name,
                    auditorium.Name,
                    showtime.StartsAt,
                    showtime.EndsAt,
                    showtime.BasePrice,
                    showtime.Status,
                    0,
                    activeSeats.Length));
            }
        }

        if (createdDtos.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
            await _cache.InvalidateNamespaceAsync("movies", cancellationToken);
        }

        return new BulkCreateShowtimesResult(createdDtos.Count, skippedOverlap, createdDtos);
    }

    public async Task<IReadOnlyCollection<BookingDetailDto>> SearchBookingsAsync(
        string? search = null,
        BookingStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int take = 100,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 500);
        var query = _db.Bookings.AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(b => b.ShowtimeSeats).ThenInclude(ss => ss.Seat)
            .Include(b => b.FoodItems)
            .Include(b => b.Payments)
            .Include(b => b.Tickets).ThenInclude(t => t.ShowtimeSeat).ThenInclude(ss => ss.Seat)
            .AsQueryable();

        if (status.HasValue)
            query = query.Where(b => b.Status == status.Value);

        if (fromDate.HasValue)
        {
            var fromUtc = new DateTimeOffset(fromDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(b => b.CreatedAt >= fromUtc);
        }

        if (toDate.HasValue)
        {
            var toUtc = new DateTimeOffset(toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(b => b.CreatedAt < toUtc);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(b =>
                b.BookingCode.ToLower().Contains(term) ||
                b.Showtime.Movie.Title.ToLower().Contains(term) ||
                b.Showtime.Auditorium.Cinema.Name.ToLower().Contains(term));
        }

        var bookings = await query
            .OrderByDescending(b => b.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

        return bookings.Select(b =>
        {
            var latestPayment = b.Payments
                .OrderByDescending(p => p.CreatedAt)
                .Select(p => new BookingPaymentDto(p.Id, p.Provider, p.ProviderTxId, p.Status, p.Amount, p.PaidAt, p.RefundedAt, p.PaymentMethod))
                .FirstOrDefault();

            var seatCodes = b.ShowtimeSeats
                .OrderBy(ss => ss.Seat.RowLabel).ThenBy(ss => ss.Seat.ColNumber)
                .Select(ss => ss.Seat.SeatCode).ToArray();

            var tickets = b.Tickets
                .Select(t => new BookingTicketDto(t.Id, t.TicketCode, t.ShowtimeSeat?.Seat?.SeatCode ?? string.Empty, t.Status, t.QrImageUrl))
                .ToArray();

            var foodItems = b.FoodItems
                .Select(f => new BookingFoodItemDto(f.FoodItemId, f.ItemNameSnapshot, f.UnitPrice, f.Quantity, f.LineTotal))
                .ToArray();

            return new BookingDetailDto(
                b.Id,
                b.BookingCode,
                b.ShowtimeId,
                b.Showtime.Movie.Title,
                b.Showtime.Auditorium.Cinema.Name,
                b.Showtime.Auditorium.Name,
                b.Showtime.StartsAt,
                b.Status,
                b.SubtotalAmount,
                b.DiscountAmount,
                b.TotalAmount,
                b.ExpiresAt,
                b.ConfirmedAt,
                b.CancelledAt,
                seatCodes,
                latestPayment,
                tickets,
                foodItems);
        }).ToArray();
    }

    public async Task<byte[]> ExportBookingsCsvAsync(
        string? search = null,
        BookingStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var items = await SearchBookingsAsync(search, status, fromDate, toDate, take: 500, cancellationToken);
        var sb = new StringBuilder();
        sb.AppendLine("BookingCode,CreatedAt,MovieTitle,Cinema,Auditorium,Showtime,Seats,Status,Subtotal,Discount,Total,PaymentMethod");

        foreach (var b in items)
        {
            static string Esc(string? s) => $"\"{(s ?? string.Empty).Replace("\"", "\"\"")}\"";
            var timestamp = (b.ConfirmedAt ?? b.ShowtimeStartsAt).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            sb.AppendLine(string.Join(",",
                Esc(b.BookingCode),
                Esc(timestamp),
                Esc(b.MovieTitle),
                Esc(b.CinemaName),
                Esc(b.AuditoriumName),
                Esc(b.ShowtimeStartsAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")),
                Esc(string.Join(" ", b.SeatCodes)),
                Esc(b.Status.ToString()),
                b.SubtotalAmount.ToString("0", CultureInfo.InvariantCulture),
                b.DiscountAmount.ToString("0", CultureInfo.InvariantCulture),
                b.TotalAmount.ToString("0", CultureInfo.InvariantCulture),
                Esc(b.LatestPayment?.PaymentMethod ?? "")));
        }

        // UTF-8 BOM for clean Vietnamese opening in Excel
        var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        return utf8Bom.GetBytes(sb.ToString());
    }

    public async Task<IReadOnlyCollection<AdminUserItemDto>> GetUsersAsync(
        string? search = null,
        string? role = null,
        int take = 100,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 200);
        var query = _db.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(u =>
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                u.FullName.ToLower().Contains(term));
        }

        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

        var now = _clock.UtcNow;
        var results = new List<AdminUserItemDto>(users.Count);

        foreach (var u in users)
        {
            var roles = await _userManager.GetRolesAsync(u);
            if (!string.IsNullOrWhiteSpace(role) && !roles.Contains(role, StringComparer.OrdinalIgnoreCase))
                continue;

            var isLocked = u.LockoutEnd.HasValue && u.LockoutEnd.Value > now;
            results.Add(new AdminUserItemDto(
                u.Id,
                u.Email ?? string.Empty,
                u.FullName,
                u.PhoneNumber,
                u.EmailConfirmed,
                isLocked,
                u.LoyaltyPoints,
                roles.ToArray(),
                u.CreatedAt));
        }

        return results;
    }

    public async Task<bool> ToggleUserLockAsync(Guid targetUserId, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (targetUserId == actorUserId)
            throw new DomainException("CANNOT_LOCK_SELF", "Bạn không thể tự khóa tài khoản quản trị của chính mình.");

        var user = await _userManager.FindByIdAsync(targetUserId.ToString())
            ?? throw new DomainException("USER_NOT_FOUND", "Không tìm thấy người dùng.");

        var isCurrentlyLocked = user.LockoutEnd.HasValue && user.LockoutEnd.Value > _clock.UtcNow;
        if (isCurrentlyLocked)
        {
            await _userManager.SetLockoutEndDateAsync(user, null);
            return false;
        }

        await _userManager.SetLockoutEnabledAsync(user, true);
        await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(10));
        await _userManager.UpdateSecurityStampAsync(user);
        return true;
    }

    public async Task ChangeUserRoleAsync(Guid targetUserId, string newRole, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (!AppRoles.All.Contains(newRole))
            throw new DomainException("ROLE_INVALID", $"Vai trò '{newRole}' không hợp lệ.");
        if (targetUserId == actorUserId && newRole != AppRoles.Admin)
            throw new DomainException("CANNOT_DEMOTE_SELF", "Bạn không thể tự hạ quyền quản trị của chính mình.");

        var user = await _userManager.FindByIdAsync(targetUserId.ToString())
            ?? throw new DomainException("USER_NOT_FOUND", "Không tìm thấy người dùng.");

        var currentRoles = await _userManager.GetRolesAsync(user);
        if (currentRoles.Count > 0)
            await _userManager.RemoveFromRolesAsync(user, currentRoles);

        await _userManager.AddToRoleAsync(user, newRole);
        await _userManager.UpdateSecurityStampAsync(user);
    }

    public async Task<IReadOnlyCollection<AdminFoodItemDto>> GetAllFoodItemsAsync(CancellationToken cancellationToken = default)
    {
        return await _db.FoodItems.AsNoTracking()
            .OrderBy(f => f.SortOrder)
            .ThenBy(f => f.Name)
            .Select(f => new AdminFoodItemDto(f.Id, f.Name, f.Description, f.Category, f.Price, f.ImageUrl, f.SortOrder, f.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminFoodItemDto> CreateFoodItemAsync(AdminFoodItemRequest request, CancellationToken cancellationToken = default)
    {
        var item = new FoodItem(request.Name, request.Description, request.Category, request.Price, request.ImageUrl, request.SortOrder, request.IsActive);
        _db.FoodItems.Add(item);
        await _db.SaveChangesAsync(cancellationToken);
        await _cache.RemoveAsync("food:active", cancellationToken);

        return new AdminFoodItemDto(item.Id, item.Name, item.Description, item.Category, item.Price, item.ImageUrl, item.SortOrder, item.IsActive);
    }

    public async Task<AdminFoodItemDto> UpdateFoodItemAsync(Guid foodItemId, AdminFoodItemRequest request, CancellationToken cancellationToken = default)
    {
        var item = await _db.FoodItems.FirstOrDefaultAsync(f => f.Id == foodItemId, cancellationToken)
            ?? throw new DomainException("FOOD_NOT_FOUND", "Không tìm thấy sản phẩm bắp nước.");

        item.Update(request.Name, request.Description, request.Category, request.Price, request.ImageUrl, request.SortOrder, request.IsActive, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        await _cache.RemoveAsync("food:active", cancellationToken);

        return new AdminFoodItemDto(item.Id, item.Name, item.Description, item.Category, item.Price, item.ImageUrl, item.SortOrder, item.IsActive);
    }

    public async Task<AdminFoodItemDto> ToggleFoodItemActiveAsync(Guid foodItemId, CancellationToken cancellationToken = default)
    {
        var item = await _db.FoodItems.FirstOrDefaultAsync(f => f.Id == foodItemId, cancellationToken)
            ?? throw new DomainException("FOOD_NOT_FOUND", "Không tìm thấy sản phẩm bắp nước.");

        item.Update(item.Name, item.Description, item.Category, item.Price, item.ImageUrl, item.SortOrder, !item.IsActive, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        await _cache.RemoveAsync("food:active", cancellationToken);

        return new AdminFoodItemDto(item.Id, item.Name, item.Description, item.Category, item.Price, item.ImageUrl, item.SortOrder, item.IsActive);
    }
}
