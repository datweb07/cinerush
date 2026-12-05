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
    private readonly IAdminOperationsService _opsService;
    private readonly ICmsAndSettingsService _cmsService;
    private readonly IAuditLogService _auditLog;
    private readonly IBookingService _bookingService;
    private readonly ICurrentUserService _currentUser;
    private readonly IOutputCacheStore _outputCache;

    public AdminController(
        IAdminManagementService adminService,
        IAdminOperationsService opsService,
        ICmsAndSettingsService cmsService,
        IAuditLogService auditLog,
        IBookingService bookingService,
        ICurrentUserService currentUser,
        IOutputCacheStore outputCache)
    {
        _adminService = adminService;
        _opsService = opsService;
        _cmsService = cmsService;
        _auditLog = auditLog;
        _bookingService = bookingService;
        _currentUser = currentUser;
        _outputCache = outputCache;
    }

    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? fromDate = null, DateOnly? toDate = null, CancellationToken ct = default)
    {
        var dashboard = await _opsService.GetEnhancedDashboardAsync(fromDate, toDate, ct);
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
            await LogAuditSafeAsync("Movie.Create", "Movie", created.Id.ToString(), $"Tạo phim mới '{created.Title}'", ct);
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
            await LogAuditSafeAsync("Movie.Delete", "Movie", movieId.ToString(), $"Xóa phim {movieId}", ct);
            TempData["SuccessMessage"] = "Đã xóa phim.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Movies));
    }

    [HttpGet]
    public async Task<IActionResult> EditMovie(Guid id, CancellationToken ct = default)
    {
        ViewBag.Genres = await _adminService.GetGenresAsync(ct);
        var model = await _opsService.GetMovieForEditAsync(id, ct);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditMovie(
        Guid id,
        string title,
        string slug,
        string synopsis,
        string director,
        string castList,
        int durationMinutes,
        DateOnly releaseDate,
        MovieStatus status,
        string ratingLabel,
        string? backdropUrl,
        string? trailerUrl,
        string language,
        string format,
        bool isFeatured,
        int[]? genreIds,
        IFormFile? posterFile,
        CancellationToken ct = default)
    {
        try
        {
            await _opsService.UpdateMovieFullAsync(
                id,
                new AdminMovieFullUpdateRequest(
                    title, slug, synopsis, director, castList, durationMinutes, releaseDate, status,
                    ratingLabel, backdropUrl, trailerUrl, language, format, isFeatured, genreIds),
                ct);

            if (posterFile is { Length: > 0 })
            {
                await using var stream = posterFile.OpenReadStream();
                await _adminService.UploadMoviePosterAsync(id, stream, posterFile.FileName, ct);
            }

            await _outputCache.EvictByTagAsync("movies", ct);
            await LogAuditSafeAsync("Movie.Update", "Movie", id.ToString(), $"Cập nhật thông tin phim '{title}'", ct);
            TempData["SuccessMessage"] = $"Đã cập nhật phim '{title}'.";
            return RedirectToAction(nameof(Movies));
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(EditMovie), new { id });
        }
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
        ViewBag.PricingRules = await _opsService.GetPricingRulesAsync(ct);
        var showtimes = await _adminService.GetShowtimesAsync(ct);
        return View(showtimes);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkCreateShowtimes(
        Guid movieId,
        Guid auditoriumId,
        DateOnly startDate,
        DateOnly endDate,
        string timeSlotsCsv,
        decimal basePrice,
        bool applyPricingRules = true,
        CancellationToken ct = default)
    {
        try
        {
            var slots = (timeSlotsCsv ?? string.Empty)
                .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            var result = await _opsService.BulkCreateShowtimesAsync(
                new BulkCreateShowtimesRequest(movieId, auditoriumId, startDate, endDate, slots, basePrice, applyPricingRules), ct);
            await _outputCache.EvictByTagAsync("movies", ct);
            await LogAuditSafeAsync("Showtime.BulkCreate", "Showtime", movieId.ToString(),
                $"Tạo hàng loạt {result.CreatedCount} suất chiếu (bỏ qua {result.SkippedOverlapCount} suất trùng)", ct);
            TempData["SuccessMessage"] = $"Đã tạo {result.CreatedCount} suất chiếu mới" +
                (result.SkippedOverlapCount > 0 ? $" (bỏ qua {result.SkippedOverlapCount} suất trùng giờ)." : ".");
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Showtimes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePricingRule(
        string name,
        bool weekendOnly,
        int? startHour,
        int? endHour,
        decimal multiplier,
        decimal flatAdjustment,
        int priority = 0,
        CancellationToken ct = default)
    {
        try
        {
            var created = await _opsService.CreatePricingRuleAsync(
                new CreatePricingRuleRequest(name, weekendOnly, startHour, endHour, multiplier, flatAdjustment, priority), ct);
            await LogAuditSafeAsync("PricingRule.Create", "PricingRule", created.Id.ToString(),
                $"Tạo quy tắc giá '{created.Name}' (x{created.Multiplier})", ct);
            TempData["SuccessMessage"] = $"Đã thêm quy tắc giá '{created.Name}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Showtimes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePricingRule(Guid ruleId, CancellationToken ct = default)
    {
        try
        {
            var updated = await _opsService.TogglePricingRuleAsync(ruleId, ct);
            await LogAuditSafeAsync("PricingRule.Toggle", "PricingRule", ruleId.ToString(),
                $"Đổi trạng thái quy tắc giá '{updated.Name}' -> {(updated.IsActive ? "Bật" : "Tắt")}", ct);
            TempData["SuccessMessage"] = $"Đã {(updated.IsActive ? "bật" : "tắt")} quy tắc giá '{updated.Name}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Showtimes));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePricingRule(Guid ruleId, CancellationToken ct = default)
    {
        try
        {
            await _opsService.DeletePricingRuleAsync(ruleId, ct);
            await LogAuditSafeAsync("PricingRule.Delete", "PricingRule", ruleId.ToString(), $"Xóa quy tắc giá {ruleId}", ct);
            TempData["SuccessMessage"] = "Đã xóa quy tắc giá.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Showtimes));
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
    public async Task<IActionResult> Bookings(
        string? search = null,
        BookingStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken ct = default)
    {
        ViewData["Search"] = search;
        ViewData["Status"] = status;
        ViewData["FromDate"] = fromDate?.ToString("yyyy-MM-dd");
        ViewData["ToDate"] = toDate?.ToString("yyyy-MM-dd");

        var bookings = await _opsService.SearchBookingsAsync(search, status, fromDate, toDate, 100, ct);
        return View(bookings);
    }

    [HttpGet]
    public async Task<IActionResult> ExportBookingsCsv(
        string? search = null,
        BookingStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken ct = default)
    {
        var bytes = await _opsService.ExportBookingsCsvAsync(search, status, fromDate, toDate, ct);
        await LogAuditSafeAsync("Booking.ExportCsv", "Booking", null, "Xuất danh sách đơn hàng CSV", ct);
        return File(bytes, "text/csv; charset=utf-8", $"cinerush-bookings-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendTicketEmail(Guid bookingId, CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            await _bookingService.ResendTicketEmailAsync(bookingId, _currentUser.UserId.Value, isStaffOrAdmin: true, ct);
            await LogAuditSafeAsync("Booking.ResendEmail", "Booking", bookingId.ToString(), $"Gửi lại email vé cho đơn {bookingId}", ct);
            TempData["SuccessMessage"] = "Đã gửi lại email vé điện tử cho khách hàng.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Bookings));
    }

    [HttpGet]
    public async Task<IActionResult> Users(string? search = null, string? role = null, CancellationToken ct = default)
    {
        ViewData["Search"] = search;
        ViewData["Role"] = role;
        var users = await _opsService.GetUsersAsync(search, role, 100, ct);
        return View(users);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleUserLock(Guid userId, CancellationToken ct = default)
    {
        try
        {
            var isLocked = await _opsService.ToggleUserLockAsync(userId, _currentUser.UserId ?? Guid.Empty, ct);
            await LogAuditSafeAsync(isLocked ? "User.Lock" : "User.Unlock", "User", userId.ToString(),
                isLocked ? $"Khóa tài khoản {userId}" : $"Mở khóa tài khoản {userId}", ct);
            TempData["SuccessMessage"] = isLocked ? "Đã khóa tài khoản người dùng." : "Đã mở khóa tài khoản người dùng.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeUserRole(Guid userId, string newRole, CancellationToken ct = default)
    {
        try
        {
            await _opsService.ChangeUserRoleAsync(userId, newRole, _currentUser.UserId ?? Guid.Empty, ct);
            await LogAuditSafeAsync("User.ChangeRole", "User", userId.ToString(), $"Đổi vai trò tài khoản {userId} thành {newRole}", ct);
            TempData["SuccessMessage"] = $"Đã cập nhật vai trò thành '{newRole}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> Food(CancellationToken ct = default)
    {
        var items = await _opsService.GetAllFoodItemsAsync(ct);
        return View(items);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateFoodItem(
        string name,
        string description,
        string category,
        decimal price,
        string? imageUrl,
        int sortOrder = 0,
        CancellationToken ct = default)
    {
        try
        {
            var created = await _opsService.CreateFoodItemAsync(
                new AdminFoodItemRequest(name, description, category, price, imageUrl, sortOrder, true), ct);
            await LogAuditSafeAsync("FoodItem.Create", "FoodItem", created.Id.ToString(), $"Thêm món F&B '{created.Name}' ({created.Price:N0}đ)", ct);
            TempData["SuccessMessage"] = $"Đã thêm món '{created.Name}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Food));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateFoodItem(
        Guid id,
        string name,
        string description,
        string category,
        decimal price,
        string? imageUrl,
        int sortOrder,
        bool isActive,
        CancellationToken ct = default)
    {
        try
        {
            var updated = await _opsService.UpdateFoodItemAsync(
                id, new AdminFoodItemRequest(name, description, category, price, imageUrl, sortOrder, isActive), ct);
            await LogAuditSafeAsync("FoodItem.Update", "FoodItem", id.ToString(), $"Cập nhật món F&B '{updated.Name}' ({updated.Price:N0}đ)", ct);
            TempData["SuccessMessage"] = $"Đã cập nhật món '{updated.Name}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Food));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleFoodItem(Guid id, CancellationToken ct = default)
    {
        try
        {
            var updated = await _opsService.ToggleFoodItemActiveAsync(id, ct);
            await LogAuditSafeAsync("FoodItem.Toggle", "FoodItem", id.ToString(),
                $"Đổi trạng thái món '{updated.Name}' -> {(updated.IsActive ? "Đang bán" : "Tạm ngưng")}", ct);
            TempData["SuccessMessage"] = $"Đã {(updated.IsActive ? "mở bán" : "tạm ngưng")} '{updated.Name}'.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Food));
    }

    [HttpGet]
    public async Task<IActionResult> AuditLogs(string? entityType = null, string? search = null, CancellationToken ct = default)
    {
        ViewData["EntityType"] = entityType;
        ViewData["Search"] = search;
        var logs = await _auditLog.GetLogsAsync(entityType, search, 150, ct);
        return View(logs);
    }

    [HttpGet]
    public async Task<IActionResult> Cms(CancellationToken ct = default)
    {
        ViewBag.Banners = await _cmsService.GetBannersAsync(false, ct);
        ViewBag.Pages = await _cmsService.GetAllPagesAsync(ct);
        ViewBag.Faqs = await _cmsService.GetFaqsAsync(false, ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateBanner(string title, string? subtitle, string imageUrl, string? linkUrl, string placement = "Hero", int sortOrder = 0, CancellationToken ct = default)
    {
        try
        {
            var created = await _cmsService.CreateBannerAsync(new CreateBannerRequest(title, subtitle, imageUrl, linkUrl, placement, sortOrder), ct);
            await LogAuditSafeAsync("Banner.Create", "Banner", created.Id.ToString(), $"Tạo banner '{created.Title}'", ct);
            TempData["SuccessMessage"] = "Đã thêm banner mới.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Cms));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleBanner(Guid id, CancellationToken ct = default)
    {
        try
        {
            await _cmsService.ToggleBannerAsync(id, ct);
            TempData["SuccessMessage"] = "Đã đổi trạng thái banner.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Cms));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteBanner(Guid id, CancellationToken ct = default)
    {
        try
        {
            await _cmsService.DeleteBannerAsync(id, ct);
            TempData["SuccessMessage"] = "Đã xóa banner.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Cms));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveCmsPage(string slug, string title, string content, bool isPublished = true, CancellationToken ct = default)
    {
        try
        {
            var saved = await _cmsService.UpsertPageAsync(new UpsertCmsPageRequest(slug, title, content, isPublished), ct);
            await LogAuditSafeAsync("CmsPage.Upsert", "CmsPage", saved.Slug, $"Cập nhật trang tĩnh '/trang/{saved.Slug}'", ct);
            TempData["SuccessMessage"] = $"Đã lưu trang '/trang/{saved.Slug}'.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Cms));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateFaq(string category, string question, string answer, int sortOrder = 0, CancellationToken ct = default)
    {
        try
        {
            await _cmsService.CreateFaqAsync(new CreateFaqRequest(category, question, answer, sortOrder), ct);
            TempData["SuccessMessage"] = "Đã thêm câu hỏi FAQ.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Cms));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteFaq(Guid id, CancellationToken ct = default)
    {
        try
        {
            await _cmsService.DeleteFaqAsync(id, ct);
            TempData["SuccessMessage"] = "Đã xóa câu hỏi FAQ.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Cms));
    }

    [HttpGet]
    public async Task<IActionResult> Moderation(string? status = null, CancellationToken ct = default)
    {
        ViewData["Status"] = status;
        var reports = await _cmsService.GetReviewReportsAsync(status, ct);
        return View(reports);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveReport(Guid reportId, bool hideReview, CancellationToken ct = default)
    {
        try
        {
            await _cmsService.ResolveReviewReportAsync(reportId, hideReview, ct);
            await LogAuditSafeAsync("ReviewReport.Resolve", "ReviewReport", reportId.ToString(),
                hideReview ? "Ẩn đánh giá vi phạm theo báo cáo" : "Bỏ qua báo cáo đánh giá", ct);
            TempData["SuccessMessage"] = hideReview ? "Đã ẩn đánh giá vi phạm." : "Đã bỏ qua báo cáo.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Moderation));
    }

    [HttpGet]
    public async Task<IActionResult> Contacts(string? status = null, CancellationToken ct = default)
    {
        ViewData["Status"] = status;
        var messages = await _cmsService.GetContactMessagesAsync(status, ct);
        return View(messages);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReplyContact(Guid id, string reply, CancellationToken ct = default)
    {
        try
        {
            await _cmsService.ReplyContactMessageAsync(id, reply, ct);
            await LogAuditSafeAsync("Contact.Reply", "ContactMessage", id.ToString(), $"Phản hồi thư liên hệ {id}", ct);
            TempData["SuccessMessage"] = "Đã gửi phản hồi qua email tới khách hàng.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Contacts));
    }

    [HttpGet]
    public async Task<IActionResult> Settings(CancellationToken ct = default)
    {
        var settings = await _cmsService.GetAllSettingsAsync(ct);
        return View(settings);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSetting(string key, string value, CancellationToken ct = default)
    {
        try
        {
            await _cmsService.UpdateSettingAsync(key, value, ct);
            await LogAuditSafeAsync("Setting.Update", "SystemSetting", key, $"Cập nhật cấu hình {key} = {value}", ct);
            TempData["SuccessMessage"] = $"Đã cập nhật cấu hình '{key}'.";
        }
        catch (Exception ex) { TempData["ErrorMessage"] = ex.Message; }
        return RedirectToAction(nameof(Settings));
    }

    [HttpGet]
    public async Task<IActionResult> ExportRevenueCsv(DateOnly? fromDate = null, DateOnly? toDate = null, CancellationToken ct = default)
    {
        var bytes = await _cmsService.ExportRevenueReportCsvAsync(fromDate, toDate, ct);
        await LogAuditSafeAsync("Report.ExportRevenueCsv", "Report", null, "Xuất báo cáo doanh thu CSV", ct);
        return File(bytes, "text/csv; charset=utf-8", $"cinerush-revenue-{DateTime.UtcNow:yyyyMMdd}.csv");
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
            await LogAuditSafeAsync("Booking.RefundCancel", "Booking", bookingId.ToString(), $"Hủy & hoàn tiền đơn hàng {bookingId}", ct);
            TempData["SuccessMessage"] = "Đã hoàn tiền đơn hàng và trả ghế về sơ đồ.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Bookings));
    }

    private async Task LogAuditSafeAsync(string action, string entityType, string? entityId, string summary, CancellationToken ct)
    {
        try
        {
            await _auditLog.LogAsync(
                _currentUser.UserId,
                _currentUser.Email ?? User.Identity?.Name ?? "admin",
                action,
                entityType,
                entityId,
                summary,
                cancellationToken: ct);
        }
        catch
        {
            // Audit log failures must never break admin business flow
        }
    }
}
