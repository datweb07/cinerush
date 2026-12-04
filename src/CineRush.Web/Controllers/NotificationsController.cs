using CineRush.Application.Common.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
public sealed class NotificationsController : Controller
{
    private readonly INotificationService _notificationService;
    private readonly ICurrentUserService _currentUser;

    public NotificationsController(INotificationService notificationService, ICurrentUserService currentUser)
    {
        _notificationService = notificationService;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var list = await _notificationService.GetUserNotificationsAsync(_currentUser.UserId.Value, 50, cancellationToken);
        return View(list);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(Guid id, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        if (_currentUser.UserId.HasValue)
        {
            await _notificationService.MarkAsReadAsync(id, _currentUser.UserId.Value, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken = default)
    {
        if (_currentUser.UserId.HasValue)
        {
            await _notificationService.MarkAllAsReadAsync(_currentUser.UserId.Value, cancellationToken);
        }

        TempData["SuccessMessage"] = "Đã đánh dấu tất cả thông báo là đã đọc.";
        return RedirectToAction(nameof(Index));
    }
}
