using CineRush.Application.Admin;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using CineRush.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace CineRush.Web.Controllers;

[Authorize(Policy = AuthPolicies.RequireAdmin)]
public sealed class AdminController : Controller
{
    private readonly IAdminManagementService _adminService;
    private readonly IBookingService _bookingService;
    private readonly ICurrentUserService _currentUser;
    private readonly IOutputCacheStore _outputCache;

    public AdminController(
        IAdminManagementService adminService,
        IBookingService bookingService,
        ICurrentUserService currentUser,
        IOutputCacheStore outputCache)
    {
        _adminService = adminService;
        _bookingService = bookingService;
        _currentUser = currentUser;
        _outputCache = outputCache;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct = default)
    {
        var dashboard = await _adminService.GetDashboardAnalyticsAsync(14, ct);
        return View(dashboard);
    }

    [HttpGet]
    public async Task<IActionResult> Movies(CancellationToken ct = default)
    {
        ViewBag.Genres = await _adminService.GetGenresAsync(ct);
        var movies = await _adminService.GetMoviesAsync(ct);
        return View(movies);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateMovie(
        string title,
        string slug,
        string synopsis,
        string director,
        string castList,
        int durationMinutes,
        DateOnly releaseDate,
        MovieStatus status,
        string ratingLabel,
        int[]? genreIds,
        IFormFile? posterFile,
        CancellationToken ct = default)
    {
        try
        {
            var created = await _adminService.CreateMovieAsync(
                new AdminMovieRequest(title, slug, synopsis, director, castList, durationMinutes, releaseDate, status, ratingLabel, genreIds),
                ct);

            if (posterFile is { Length: > 0 })
            {
                await using var stream = posterFile.OpenReadStream();
                await _adminService.UploadMoviePosterAsync(created.Id, stream, posterFile.FileName, ct);
            }

            await _outputCache.EvictByTagAsync("movies", ct);
            TempData["SuccessMessage"] = $"Đã tạo phim '{created.Title}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Movies));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UploadPoster(Guid movieId, IFormFile posterFile, CancellationToken ct = default)
    {
        try
        {
            if (posterFile is null || posterFile.Length == 0)
                throw new InvalidOperationException("Vui lòng chọn một tệp ảnh hợp lệ.");

            await using var stream = posterFile.OpenReadStream();
            await _adminService.UploadMoviePosterAsync(movieId, stream, posterFile.FileName, ct);
            await _outputCache.EvictByTagAsync("movies", ct);
            TempData["SuccessMessage"] = "Đã cập nhật ảnh poster thành công.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Movies));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMovie(Guid movieId, CancellationToken ct = default)
    {
        try
        {
            await _adminService.DeleteMovieAsync(movieId, ct);
            await _outputCache.EvictByTagAsync("movies", ct);
            TempData["SuccessMessage"] = "Đã xóa phim.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Movies));
    }

    [HttpGet]
    public async Task<IActionResult> Cinemas(CancellationToken ct = default)
    {
        var cinemas = await _adminService.GetCinemasAsync(ct);
        return View(cinemas);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCinema(string name, string city, string address, CancellationToken ct = default)
    {
        try
        {
            await _adminService.CreateCinemaAsync(new CreateCinemaRequest(name, city, address), ct);
            TempData["SuccessMessage"] = $"Đã thêm rạp '{name}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Cinemas));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAuditorium(
        Guid cinemaId,
        string name,
        int totalRows,
        int totalCols,
        int vipFromRow = 4,
        int coupleFromRow = 6,
        CancellationToken ct = default)
    {
        try
        {
            await _adminService.CreateAuditoriumAsync(
                new CreateAuditoriumRequest(cinemaId, name, totalRows, totalCols, vipFromRow, coupleFromRow), ct);
            TempData["SuccessMessage"] = $"Đã tạo phòng chiếu '{name}' với {totalRows * totalCols} ghế.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Cinemas));
    }

    [HttpGet]
    public async Task<IActionResult> SeatDesigner(Guid auditoriumId, CancellationToken ct = default)
    {
        var layout = await _adminService.GetSeatLayoutAsync(auditoriumId, ct);
        return View(layout);
    }

    [HttpGet]
    public async Task<IActionResult> Showtimes(CancellationToken ct = default)
    {
        ViewBag.Movies = await _adminService.GetMoviesAsync(ct);
        ViewBag.Cinemas = await _adminService.GetCinemasAsync(ct);
        var showtimes = await _adminService.GetShowtimesAsync(ct);
        return View(showtimes);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateShowtime(Guid movieId, Guid auditoriumId, DateTime startsAtLocal, decimal basePrice, CancellationToken ct = default)
    {
        try
        {
            var startsAt = new DateTimeOffset(DateTime.SpecifyKind(startsAtLocal, DateTimeKind.Local));
            await _adminService.CreateShowtimeAsync(new CreateShowtimeRequest(movieId, auditoriumId, startsAt, basePrice), ct);
            await _outputCache.EvictByTagAsync("movies", ct);
            TempData["SuccessMessage"] = "Đã tạo suất chiếu mới.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Showtimes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelShowtime(Guid showtimeId, CancellationToken ct = default)
    {
        try
        {
            await _adminService.CancelShowtimeAsync(showtimeId, ct);
            await _outputCache.EvictByTagAsync("movies", ct);
            TempData["SuccessMessage"] = "Đã hủy suất chiếu.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Showtimes));
    }

    [HttpGet]
    public async Task<IActionResult> Vouchers(CancellationToken ct = default)
    {
        var vouchers = await _adminService.GetVouchersAsync(ct);
        return View(vouchers);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateVoucher(
        string code,
        DiscountType discountType,
        decimal discountValue,
        decimal minOrderAmount,
        decimal? maxDiscountAmount,
        int usageLimit,
        DateTime validFrom,
        DateTime validTo,
        CancellationToken ct = default)
    {
        try
        {
            await _adminService.CreateVoucherAsync(new CreateVoucherRequest(
                code, discountType, discountValue, minOrderAmount, maxDiscountAmount, usageLimit,
                new DateTimeOffset(DateTime.SpecifyKind(validFrom, DateTimeKind.Local)),
                new DateTimeOffset(DateTime.SpecifyKind(validTo, DateTimeKind.Local))), ct);
            TempData["SuccessMessage"] = $"Đã tạo mã ưu đãi '{code.ToUpperInvariant()}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Vouchers));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleVoucher(Guid voucherId, CancellationToken ct = default)
    {
        try
        {
            await _adminService.ToggleVoucherActiveAsync(voucherId, ct);
            TempData["SuccessMessage"] = "Đã cập nhật trạng thái mã ưu đãi.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Vouchers));
    }

    [HttpGet]
    public async Task<IActionResult> Bookings(CancellationToken ct = default)
    {
        var bookings = await _adminService.GetRecentBookingsAsync(50, ct);
        return View(bookings);
    }

    [HttpGet]
    public IActionResult SystemMonitor() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RefundBooking(Guid bookingId, CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            await _bookingService.CancelBookingAsync(bookingId, _currentUser.UserId.Value, isAdmin: true, ct);
            TempData["SuccessMessage"] = "Đã hoàn tiền đơn hàng và trả ghế về sơ đồ.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Bookings));
    }
}
