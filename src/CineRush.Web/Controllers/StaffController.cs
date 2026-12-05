using CineRush.Application.Admin;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

[Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
public sealed class StaffController : Controller
{
    private readonly IStaffOperationsService _staffOps;
    private readonly IBookingService _bookingService;
    private readonly ICurrentUserService _currentUser;

    public StaffController(
        IStaffOperationsService staffOps,
        IBookingService bookingService,
        ICurrentUserService currentUser)
    {
        _staffOps = staffOps;
        _bookingService = bookingService;
        _currentUser = currentUser;
    }

    [HttpGet]
    public IActionResult CheckIn() => View();

    [HttpGet]
    public async Task<IActionResult> Pos(Guid? showtimeId = null, CancellationToken ct = default)
    {
        var showtimes = await _staffOps.GetTodayShowtimeStatsAsync(ct);
        ViewBag.Showtimes = showtimes;

        var selectedId = showtimeId ?? showtimes.FirstOrDefault()?.ShowtimeId;
        if (selectedId.HasValue)
        {
            var seatMap = await _bookingService.GetShowtimeSeatMapAsync(selectedId.Value, _currentUser.UserId, ct);
            return View(seatMap);
        }

        return View(model: null);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PosSell(
        Guid showtimeId,
        Guid[] showtimeSeatIds,
        string paymentMethod = "POS-Cash",
        string? voucherCode = null,
        CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            var booking = await _staffOps.CreateCounterPosSaleAsync(
                _currentUser.UserId.Value,
                new StaffPosSaleRequest(showtimeId, showtimeSeatIds, paymentMethod, voucherCode),
                ct);
            TempData["SuccessMessage"] = $"Xuất vé tại quầy thành công! Mã đơn: {booking.BookingCode} ({booking.TotalAmount:N0}đ).";
            return RedirectToAction("Confirmation", "Bookings", new { id = booking.Id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Pos), new { showtimeId });
        }
    }
}
