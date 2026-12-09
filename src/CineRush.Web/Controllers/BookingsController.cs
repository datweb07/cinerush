using CineRush.Application.Admin;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public sealed class BookingsController : Controller
{
    private readonly IBookingService _bookingService;
    private readonly IFoodCatalogService _foodCatalogService;
    private readonly IEnumerable<IPaymentGateway> _paymentGateways;
    private readonly ICurrentUserService _currentUser;
    private readonly ICmsAndSettingsService _settingsService;

    public BookingsController(
        IBookingService bookingService,
        IFoodCatalogService foodCatalogService,
        IEnumerable<IPaymentGateway> paymentGateways,
        ICurrentUserService currentUser,
        ICmsAndSettingsService settingsService)
    {
        _bookingService = bookingService;
        _foodCatalogService = foodCatalogService;
        _paymentGateways = paymentGateways;
        _currentUser = currentUser;
        _settingsService = settingsService;
    }

    [HttpGet]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    public async Task<IActionResult> SelectSeats(Guid showtimeId, CancellationToken cancellationToken = default)
    {
        var seatMap = await _bookingService.GetShowtimeSeatMapAsync(showtimeId, _currentUser.UserId, cancellationToken);
        ViewBag.FoodItems = await _foodCatalogService.GetActiveFoodItemsAsync(cancellationToken);
        ViewBag.VnPayEnabled = _paymentGateways.Any(g => g.Name == "VNPay" && g.IsConfigured);
        var seat3dRaw = await _settingsService.GetSettingAsync("feature.seat3d.enabled", cancellationToken);
        ViewBag.Seat3dEnabled = !string.Equals(seat3dRaw, "false", StringComparison.OrdinalIgnoreCase);
        return View(seatMap);
    }

    /// <summary>
    /// Read-only live seat map view so customers can share a link with friends to coordinate seating.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ShareSeatMap(Guid showtimeId, string? seats = null, CancellationToken cancellationToken = default)
    {
        var seatMap = await _bookingService.GetShowtimeSeatMapAsync(showtimeId, null, cancellationToken);
        ViewData["HighlightedSeats"] = seats ?? string.Empty;
        return View(seatMap);
    }

    [HttpGet]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    public async Task<IActionResult> Confirmation(Guid id, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);
        var booking = await _bookingService.GetBookingByIdAsync(id, _currentUser.UserId.Value, isStaffOrAdmin, cancellationToken);
        return View(booking);
    }

    /// <summary>
    /// Generates an RFC 5545 .ics calendar file so customers can add their movie showtime to Google/Apple/Outlook Calendar.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    public async Task<IActionResult> Calendar(Guid id, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);
        var booking = await _bookingService.GetBookingByIdAsync(id, _currentUser.UserId.Value, isStaffOrAdmin, cancellationToken);

        var startUtc = booking.ShowtimeStartsAt.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'");
        var endUtc = booking.ShowtimeStartsAt.AddHours(2).UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'");
        var stampUtc = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        var seats = string.Join(", ", booking.SeatCodes);

        var ics = string.Join("\r\n",
        [
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//CineRush Cinema//Ticket Booking//VI",
            "CALSCALE:GREGORIAN",
            "BEGIN:VEVENT",
            $"UID:cinerush-{booking.Id:N}@cinerush.vn",
            $"DTSTAMP:{stampUtc}",
            $"DTSTART:{startUtc}",
            $"DTEND:{endUtc}",
            $"SUMMARY:Xem phim: {booking.MovieTitle}",
            $"LOCATION:{booking.CinemaName} - {booking.AuditoriumName}",
            $"DESCRIPTION:Mã đơn: {booking.BookingCode} | Ghế: {seats}",
            "END:VEVENT",
            "END:VCALENDAR",
            ""
        ]);

        return File(System.Text.Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", $"cinerush-{booking.BookingCode}.ics");
    }

    [HttpPost]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendTicketEmail(Guid id, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            var isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);
            await _bookingService.ResendTicketEmailAsync(id, _currentUser.UserId.Value, isStaffOrAdmin, cancellationToken);
            TempData["SuccessMessage"] = "Đã gửi lại email chứa thông tin vé điện tử tới hộp thư của bạn.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Confirmation), new { id });
    }

    [HttpGet]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    public async Task<IActionResult> MyBookings(CineRush.Domain.Enums.BookingStatus? status = null, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var bookings = await _bookingService.GetUserBookingsAsync(_currentUser.UserId.Value, cancellationToken);
        if (status.HasValue)
        {
            bookings = bookings.Where(b => b.Status == status.Value).ToArray();
        }

        ViewData["SelectedStatus"] = status;
        return View(bookings);
    }

    [HttpPost]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            await _bookingService.CancelBookingAsync(id, _currentUser.UserId.Value, User.IsInRole(AppRoles.Admin), cancellationToken);
            TempData["SuccessMessage"] = "Đã hủy đơn đặt vé và hoàn trả ghế thành công.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(MyBookings));
    }
}
