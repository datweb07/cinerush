using CineRush.Application.Admin;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Admin;

public sealed class AdminManagementService : IAdminManagementService
{
    private const string MoviesCacheNamespace = "movies";

    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ICacheService _cache;
    private readonly IImageStorageService _imageStorage;
    private readonly IValidator<AdminMovieRequest> _movieValidator;
    private readonly IValidator<CreateShowtimeRequest> _showtimeValidator;
    private readonly IValidator<CreateVoucherRequest> _voucherValidator;

    public AdminManagementService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        ICacheService cache,
        IImageStorageService imageStorage,
        IValidator<AdminMovieRequest> movieValidator,
        IValidator<CreateShowtimeRequest> showtimeValidator,
        IValidator<CreateVoucherRequest> voucherValidator)
    {
        _db = db;
        _clock = clock;
        _cache = cache;
        _imageStorage = imageStorage;
        _movieValidator = movieValidator;
        _showtimeValidator = showtimeValidator;
        _voucherValidator = voucherValidator;
    }

    public async Task<AdminDashboardDto> GetDashboardAnalyticsAsync(int days = 14, CancellationToken cancellationToken = default)
    {
        days = Math.Clamp(days, 1, 90);
        var now = _clock.UtcNow;
        var since = now.AddDays(-days);

        var confirmedBookings = await _db.Bookings
            .AsNoTracking()
            .Where(b => b.Status == BookingStatus.Confirmed)
            .Select(b => new
            {
                b.Id,
                b.TotalAmount,
                ConfirmedAt = b.ConfirmedAt ?? b.CreatedAt,
                MovieTitle = b.Showtime.Movie.Title,
                TicketCount = b.Tickets.Count
            })
            .ToListAsync(cancellationToken);

        var totalRevenue = confirmedBookings.Sum(b => b.TotalAmount);
        var totalTicketsSold = confirmedBookings.Sum(b => b.TicketCount);

        var revenueByDay = Enumerable.Range(0, days)
            .Select(offset => since.UtcDateTime.Date.AddDays(offset + 1))
            .Select(day =>
            {
                var dayBookings = confirmedBookings.Where(b => b.ConfirmedAt.UtcDateTime.Date == day).ToArray();
                return new DailyRevenuePointDto(
                    day.ToString("MM-dd"),
                    dayBookings.Sum(b => b.TotalAmount),
                    dayBookings.Length);
            })
            .ToArray();

        var topMovies = confirmedBookings
            .GroupBy(b => b.MovieTitle)
            .Select(g => new MovieRevenuePointDto(g.Key, g.Sum(x => x.TotalAmount), g.Sum(x => x.TicketCount)))
            .OrderByDescending(x => x.Revenue)
            .Take(8)
            .ToArray();

        var showtimeStats = await _db.Showtimes
            .AsNoTracking()
            .Where(s => s.Status == ShowtimeStatus.Scheduled)
            .OrderBy(s => s.StartsAt)
            .Take(12)
            .Select(s => new
            {
                MovieTitle = s.Movie.Title,
                s.StartsAt,
                AuditoriumName = s.Auditorium.Name,
                SoldSeats = s.ShowtimeSeats.Count(ss => ss.Status == ShowtimeSeatStatus.Sold),
                TotalSeats = s.ShowtimeSeats.Count
            })
            .ToListAsync(cancellationToken);

        var occupancyPoints = showtimeStats.Select(s =>
        {
            var pct = s.TotalSeats == 0 ? 0d : Math.Round((double)s.SoldSeats / s.TotalSeats * 100d, 1);
            var shortTitle = s.MovieTitle.Length > 18 ? s.MovieTitle[..18] + "…" : s.MovieTitle;
            return new ShowtimeOccupancyPointDto(
                $"{shortTitle} ({s.StartsAt:MM/dd HH:mm})",
                s.SoldSeats,
                s.TotalSeats,
                pct);
        }).ToArray();

        var avgOccupancy = occupancyPoints.Length == 0
            ? 0d
            : Math.Round(occupancyPoints.Average(x => x.OccupancyPercent), 1);

        var activeMoviesCount = await _db.Movies
            .AsNoTracking()
            .CountAsync(m => m.Status == MovieStatus.NowShowing, cancellationToken);

        return new AdminDashboardDto(
            totalRevenue,
            confirmedBookings.Count,
            totalTicketsSold,
            avgOccupancy,
            activeMoviesCount,
            revenueByDay,
            topMovies,
            occupancyPoints);
    }

    public async Task<IReadOnlyCollection<GenreDto>> GetGenresAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Genres.AsNoTracking()
            .OrderBy(g => g.Name)
            .Select(g => new GenreDto(g.Id, g.Name, g.Slug))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<AdminMovieListItemDto>> GetMoviesAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Movies.AsNoTracking()
            .OrderByDescending(m => m.CreatedAt)
            .Take(100)
            .Select(m => new AdminMovieListItemDto(
                m.Id, m.Title, m.Slug, m.Director, m.DurationMinutes, m.ReleaseDate,
                m.Status, m.RatingLabel, m.PosterUrl,
                m.MovieGenres.Select(mg => mg.Genre.Name).ToArray()))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminMovieListItemDto> CreateMovieAsync(AdminMovieRequest request, CancellationToken cancellationToken = default)
    {
        await _movieValidator.ValidateAndThrowAsync(request, cancellationToken);

        var slug = request.Slug.Trim().ToLowerInvariant();
        if (await _db.Movies.AnyAsync(m => m.Slug == slug, cancellationToken))
            throw new DomainException("MOVIE_SLUG_ALREADY_EXISTS", $"Movie slug '{slug}' already exists.");

        var movie = new Movie(
            request.Title,
            slug,
            request.Synopsis ?? string.Empty,
            request.Director,
            request.CastList ?? string.Empty,
            request.DurationMinutes,
            request.ReleaseDate,
            request.Status,
            request.RatingLabel);

        _db.Movies.Add(movie);

        if (request.GenreIds is { Count: > 0 })
        {
            foreach (var genreId in request.GenreIds.Distinct())
            {
                _db.MovieGenres.Add(new MovieGenre(movie.Id, genreId));
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateNamespaceAsync(MoviesCacheNamespace, cancellationToken);

        var genres = await _db.MovieGenres.AsNoTracking()
            .Where(mg => mg.MovieId == movie.Id)
            .Select(mg => mg.Genre.Name)
            .ToListAsync(cancellationToken);

        return new AdminMovieListItemDto(
            movie.Id, movie.Title, movie.Slug, movie.Director, movie.DurationMinutes,
            movie.ReleaseDate, movie.Status, movie.RatingLabel, movie.PosterUrl, genres);
    }

    public async Task<AdminMovieListItemDto> UpdateMovieAsync(Guid movieId, AdminMovieRequest request, CancellationToken cancellationToken = default)
    {
        await _movieValidator.ValidateAndThrowAsync(request, cancellationToken);

        var movie = await _db.Movies.Include(m => m.MovieGenres).FirstOrDefaultAsync(m => m.Id == movieId, cancellationToken)
            ?? throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        movie.UpdateDetails(
            request.Title,
            request.Synopsis ?? string.Empty,
            request.Director,
            request.CastList ?? string.Empty,
            request.DurationMinutes,
            request.ReleaseDate,
            request.Status,
            request.RatingLabel,
            _clock.UtcNow);

        if (request.GenreIds is not null)
        {
            _db.MovieGenres.RemoveRange(movie.MovieGenres);
            foreach (var genreId in request.GenreIds.Distinct())
            {
                _db.MovieGenres.Add(new MovieGenre(movie.Id, genreId));
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateNamespaceAsync(MoviesCacheNamespace, cancellationToken);

        var genres = await _db.MovieGenres.AsNoTracking()
            .Where(mg => mg.MovieId == movie.Id)
            .Select(mg => mg.Genre.Name)
            .ToListAsync(cancellationToken);

        return new AdminMovieListItemDto(
            movie.Id, movie.Title, movie.Slug, movie.Director, movie.DurationMinutes,
            movie.ReleaseDate, movie.Status, movie.RatingLabel, movie.PosterUrl, genres);
    }

    public async Task<string> UploadMoviePosterAsync(Guid movieId, Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var movie = await _db.Movies.FirstOrDefaultAsync(m => m.Id == movieId, cancellationToken)
            ?? throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        var oldPublicId = movie.PosterPublicId;
        var upload = await _imageStorage.UploadImageAsync(content, fileName, "posters", cancellationToken);
        movie.UpdatePoster(upload.Url, upload.PublicId, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateNamespaceAsync(MoviesCacheNamespace, cancellationToken);

        if (!string.IsNullOrWhiteSpace(oldPublicId))
        {
            await _imageStorage.DeleteImageAsync(oldPublicId, cancellationToken);
        }

        return upload.Url;
    }

    public async Task DeleteMovieAsync(Guid movieId, CancellationToken cancellationToken = default)
    {
        var movie = await _db.Movies.FirstOrDefaultAsync(m => m.Id == movieId, cancellationToken)
            ?? throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        var hasShowtimes = await _db.Showtimes.AnyAsync(s => s.MovieId == movieId, cancellationToken);
        if (hasShowtimes)
            throw new DomainException("MOVIE_HAS_SHOWTIMES", "Cannot delete a movie with existing showtimes; archive it instead.");

        var publicId = movie.PosterPublicId;
        _db.Movies.Remove(movie);
        await _db.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateNamespaceAsync(MoviesCacheNamespace, cancellationToken);

        if (!string.IsNullOrWhiteSpace(publicId))
        {
            await _imageStorage.DeleteImageAsync(publicId, cancellationToken);
        }
    }

    public async Task<IReadOnlyCollection<CinemaWithAuditoriumsDto>> GetCinemasAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Cinemas.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CinemaWithAuditoriumsDto(
                c.Id, c.Name, c.City, c.Address, c.IsActive,
                c.Auditoriums.OrderBy(a => a.Name).Select(a => new AuditoriumSummaryDto(
                    a.Id, c.Id, c.Name, a.Name, a.TotalRows, a.TotalCols,
                    a.Seats.Count(s => s.IsActive))).ToArray()))
            .ToListAsync(cancellationToken);
    }

    public async Task<CinemaWithAuditoriumsDto> CreateCinemaAsync(CreateCinemaRequest request, CancellationToken cancellationToken = default)
    {
        var cinema = new Cinema(request.Name, request.City, request.Address);
        _db.Cinemas.Add(cinema);
        await _db.SaveChangesAsync(cancellationToken);

        return new CinemaWithAuditoriumsDto(cinema.Id, cinema.Name, cinema.City, cinema.Address, cinema.IsActive, Array.Empty<AuditoriumSummaryDto>());
    }

    public async Task<AuditoriumSummaryDto> CreateAuditoriumAsync(CreateAuditoriumRequest request, CancellationToken cancellationToken = default)
    {
        if (request.TotalRows is < 1 or > 20 || request.TotalCols is < 1 or > 24)
            throw new DomainException("AUDITORIUM_DIMENSIONS_INVALID", "Rows must be 1..20 and columns must be 1..24.");

        var cinema = await _db.Cinemas.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CinemaId, cancellationToken)
            ?? throw new DomainException("CINEMA_NOT_FOUND", "Cinema not found.");

        var auditorium = new Auditorium(request.CinemaId, request.Name, request.TotalRows, request.TotalCols);
        _db.Auditoriums.Add(auditorium);

        var seats = new List<Seat>(request.TotalRows * request.TotalCols);
        for (var r = 0; r < request.TotalRows; r++)
        {
            var rowLabel = ((char)('A' + r)).ToString();
            var rowNumber = r + 1;
            var seatType = rowNumber >= request.CoupleFromRow
                ? SeatType.Couple
                : rowNumber >= request.VipFromRow
                    ? SeatType.Vip
                    : SeatType.Standard;

            for (var c = 1; c <= request.TotalCols; c++)
            {
                seats.Add(new Seat(auditorium.Id, rowLabel, c, seatType));
            }
        }

        _db.Seats.AddRange(seats);
        await _db.SaveChangesAsync(cancellationToken);

        return new AuditoriumSummaryDto(auditorium.Id, cinema.Id, cinema.Name, auditorium.Name, auditorium.TotalRows, auditorium.TotalCols, seats.Count);
    }

    public async Task<AuditoriumSeatLayoutDto> GetSeatLayoutAsync(Guid auditoriumId, CancellationToken cancellationToken = default)
    {
        var auditorium = await _db.Auditoriums.AsNoTracking()
            .Include(a => a.Cinema)
            .Include(a => a.Seats)
            .FirstOrDefaultAsync(a => a.Id == auditoriumId, cancellationToken)
            ?? throw new DomainException("AUDITORIUM_NOT_FOUND", "Auditorium not found.");

        var seats = auditorium.Seats
            .OrderBy(s => s.RowLabel)
            .ThenBy(s => s.ColNumber)
            .Select(s => new SeatLayoutItemDto(s.Id, s.RowLabel, s.ColNumber, s.SeatCode, s.SeatType, s.IsActive, s.IsAccessible))
            .ToArray();

        return new AuditoriumSeatLayoutDto(
            auditorium.Id,
            auditorium.Cinema.Name,
            auditorium.Name,
            auditorium.TotalRows,
            auditorium.TotalCols,
            seats,
            auditorium.Experience,
            auditorium.ScreenWidthM,
            auditorium.ScreenHeightM,
            auditorium.ScreenCurvature,
            auditorium.ScreenDistanceM,
            auditorium.RowPitchM,
            auditorium.SeatPitchM,
            auditorium.RiserHeightM,
            auditorium.ParseAisleAfterColumns(),
            auditorium.LayoutVersion);
    }

    public async Task<AuditoriumSeatLayoutDto> UpdateSeatLayoutAsync(
        Guid auditoriumId,
        UpdateSeatLayoutRequest request,
        CancellationToken cancellationToken = default)
    {
        var auditorium = await _db.Auditoriums
            .Include(a => a.Seats)
            .FirstOrDefaultAsync(a => a.Id == auditoriumId, cancellationToken)
            ?? throw new DomainException("AUDITORIUM_NOT_FOUND", "Auditorium or seats not found.");

        if (auditorium.Seats.Count == 0)
            throw new DomainException("AUDITORIUM_NOT_FOUND", "Auditorium or seats not found.");

        var updatesById = request.Seats.ToDictionary(s => s.SeatId);
        var now = _clock.UtcNow;

        foreach (var seat in auditorium.Seats)
        {
            if (updatesById.TryGetValue(seat.Id, out var update))
            {
                seat.Update(update.SeatType, update.IsActive, now, update.IsAccessible);
            }
        }

        if (request.Geometry is not null)
        {
            var g = request.Geometry;
            auditorium.UpdateGeometry(
                g.Experience,
                g.ScreenWidthM,
                g.ScreenHeightM,
                g.ScreenCurvature,
                g.ScreenDistanceM,
                g.RowPitchM,
                g.SeatPitchM,
                g.RiserHeightM,
                g.AisleAfterColumns,
                now);
        }
        else
        {
            auditorium.BumpLayoutVersion(now);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await GetSeatLayoutAsync(auditoriumId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<AdminShowtimeDto>> GetShowtimesAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Showtimes.AsNoTracking()
            .OrderByDescending(s => s.StartsAt)
            .Take(80)
            .Select(s => new AdminShowtimeDto(
                s.Id,
                s.MovieId,
                s.Movie.Title,
                s.Auditorium.Cinema.Name,
                s.Auditorium.Name,
                s.StartsAt,
                s.EndsAt,
                s.BasePrice,
                s.Status,
                s.ShowtimeSeats.Count(ss => ss.Status == ShowtimeSeatStatus.Sold),
                s.ShowtimeSeats.Count))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminShowtimeDto> CreateShowtimeAsync(CreateShowtimeRequest request, CancellationToken cancellationToken = default)
    {
        await _showtimeValidator.ValidateAndThrowAsync(request, cancellationToken);

        var movie = await _db.Movies.AsNoTracking().FirstOrDefaultAsync(m => m.Id == request.MovieId, cancellationToken)
            ?? throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        var auditorium = await _db.Auditoriums.AsNoTracking()
            .Include(a => a.Cinema)
            .Include(a => a.Seats)
            .FirstOrDefaultAsync(a => a.Id == request.AuditoriumId, cancellationToken)
            ?? throw new DomainException("AUDITORIUM_NOT_FOUND", "Auditorium not found.");

        var startsAtUtc = request.StartsAt.ToUniversalTime();
        var endsAtUtc = startsAtUtc.AddMinutes(movie.DurationMinutes + 15);

        // Guard against overlapping showtimes in the same auditorium
        var overlap = await _db.Showtimes.AsNoTracking().AnyAsync(s =>
            s.AuditoriumId == request.AuditoriumId &&
            s.Status == ShowtimeStatus.Scheduled &&
            s.StartsAt < endsAtUtc &&
            s.EndsAt > startsAtUtc, cancellationToken);

        if (overlap)
            throw new DomainException("SHOWTIME_OVERLAP_CONFLICT", "Another scheduled showtime overlaps in this auditorium.");

        var showtime = new Showtime(movie.Id, auditorium.Id, startsAtUtc, endsAtUtc, request.BasePrice);
        _db.Showtimes.Add(showtime);

        var activeSeats = auditorium.Seats.Where(s => s.IsActive).ToArray();
        var showtimeSeats = activeSeats
            .Select(seat => new ShowtimeSeat(showtime.Id, seat.Id, showtime.CalculateSeatPrice(seat.SeatType)))
            .ToArray();

        _db.ShowtimeSeats.AddRange(showtimeSeats);
        await _db.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateNamespaceAsync(MoviesCacheNamespace, cancellationToken);

        return new AdminShowtimeDto(
            showtime.Id, movie.Id, movie.Title, auditorium.Cinema.Name, auditorium.Name,
            showtime.StartsAt, showtime.EndsAt, showtime.BasePrice, showtime.Status, 0, showtimeSeats.Length);
    }

    public async Task CancelShowtimeAsync(Guid showtimeId, CancellationToken cancellationToken = default)
    {
        var showtime = await _db.Showtimes.FirstOrDefaultAsync(s => s.Id == showtimeId, cancellationToken)
            ?? throw new DomainException("SHOWTIME_NOT_FOUND", "Showtime not found.");

        showtime.Cancel(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateNamespaceAsync(MoviesCacheNamespace, cancellationToken);
    }

    public async Task<IReadOnlyCollection<AdminVoucherDto>> GetVouchersAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Vouchers.AsNoTracking()
            .OrderByDescending(v => v.CreatedAt)
            .Select(v => new AdminVoucherDto(
                v.Id, v.Code, v.DiscountType, v.DiscountValue, v.MinOrderAmount,
                v.MaxDiscountAmount, v.UsageLimit, v.UsedCount, v.ValidFrom, v.ValidTo, v.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminVoucherDto> CreateVoucherAsync(CreateVoucherRequest request, CancellationToken cancellationToken = default)
    {
        await _voucherValidator.ValidateAndThrowAsync(request, cancellationToken);

        var code = request.Code.Trim().ToUpperInvariant();
        if (await _db.Vouchers.AnyAsync(v => v.Code == code, cancellationToken))
            throw new DomainException("VOUCHER_CODE_ALREADY_EXISTS", $"Voucher code '{code}' already exists.");

        var voucher = new Voucher(
            code,
            request.DiscountType,
            request.DiscountValue,
            request.MinOrderAmount,
            request.MaxDiscountAmount,
            request.UsageLimit,
            request.ValidFrom.ToUniversalTime(),
            request.ValidTo.ToUniversalTime());

        _db.Vouchers.Add(voucher);
        await _db.SaveChangesAsync(cancellationToken);

        return new AdminVoucherDto(
            voucher.Id, voucher.Code, voucher.DiscountType, voucher.DiscountValue, voucher.MinOrderAmount,
            voucher.MaxDiscountAmount, voucher.UsageLimit, voucher.UsedCount, voucher.ValidFrom, voucher.ValidTo, voucher.IsActive);
    }

    public async Task<AdminVoucherDto> ToggleVoucherActiveAsync(Guid voucherId, CancellationToken cancellationToken = default)
    {
        var voucher = await _db.Vouchers.FirstOrDefaultAsync(v => v.Id == voucherId, cancellationToken)
            ?? throw new DomainException("VOUCHER_NOT_FOUND", "Voucher not found.");

        var nextActive = !voucher.IsActive;
        await _db.Vouchers
            .Where(v => v.Id == voucherId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(v => v.IsActive, nextActive)
                .SetProperty(v => v.UpdatedAt, _clock.UtcNow), cancellationToken);

        return new AdminVoucherDto(
            voucher.Id, voucher.Code, voucher.DiscountType, voucher.DiscountValue, voucher.MinOrderAmount,
            voucher.MaxDiscountAmount, voucher.UsageLimit, voucher.UsedCount, voucher.ValidFrom, voucher.ValidTo, nextActive);
    }

    public async Task<IReadOnlyCollection<BookingDetailDto>> GetRecentBookingsAsync(int limit = 50, CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 200);
        var bookings = await _db.Bookings.AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(b => b.ShowtimeSeats).ThenInclude(ss => ss.Seat)
            .Include(b => b.Payments)
            .Include(b => b.Tickets).ThenInclude(t => t.ShowtimeSeat).ThenInclude(ss => ss.Seat)
            .OrderByDescending(b => b.CreatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return bookings.Select(b =>
        {
            var latestPayment = b.Payments
                .OrderByDescending(p => p.CreatedAt)
                .Select(p => new BookingPaymentDto(p.Id, p.Provider, p.ProviderTxId, p.Status, p.Amount, p.PaidAt, p.RefundedAt))
                .FirstOrDefault();

            var seatCodes = b.ShowtimeSeats
                .OrderBy(ss => ss.Seat.RowLabel).ThenBy(ss => ss.Seat.ColNumber)
                .Select(ss => ss.Seat.SeatCode).ToArray();

            var tickets = b.Tickets
                .Select(t => new BookingTicketDto(t.Id, t.TicketCode, t.ShowtimeSeat?.Seat?.SeatCode ?? string.Empty, t.Status, t.QrImageUrl))
                .ToArray();

            return new BookingDetailDto(
                b.Id, b.BookingCode, b.ShowtimeId, b.Showtime.Movie.Title,
                b.Showtime.Auditorium.Cinema.Name, b.Showtime.Auditorium.Name,
                b.Showtime.StartsAt, b.Status, b.SubtotalAmount, b.DiscountAmount,
                b.TotalAmount, b.ExpiresAt, b.ConfirmedAt, b.CancelledAt,
                seatCodes, latestPayment, tickets);
        }).ToArray();
    }
}
