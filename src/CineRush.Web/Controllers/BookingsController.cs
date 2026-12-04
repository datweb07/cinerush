using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public sealed class BookingsController : Controller
{
    private readonly IBookingService _bookingService;
    private readonly ICurrentUserService _currentUser;

    public BookingsController(IBookingService bookingService, ICurrentUserService currentUser)
    {
        _bookingService = bookingService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    public async Task<IActionResult> SelectSeats(Guid showtimeId, CancellationToken cancellationToken = default)
    {
        var seatMap = await _bookingService.GetShowtimeSeatMapAsync(showtimeId, _currentUser.UserId, cancellationToken);
        return View(seatMap);
    }

    [HttpGet]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    public async Task<IActionResult> MyBookings(CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var bookings = await _bookingService.GetUserBookingsAsync(_currentUser.UserId.Value, cancellationToken);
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
