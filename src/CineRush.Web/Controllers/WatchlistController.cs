using CineRush.Application.Common.Interfaces;
using CineRush.Application.Watchlist;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
public sealed class WatchlistController : Controller
{
    private readonly IWatchlistService _watchlistService;
    private readonly ICurrentUserService _currentUser;

    public WatchlistController(IWatchlistService watchlistService, ICurrentUserService currentUser)
    {
        _watchlistService = watchlistService;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var items = await _watchlistService.GetUserWatchlistAsync(_currentUser.UserId.Value, cancellationToken);
        return View(items);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(Guid movieId, bool notifyOnRelease = true, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var result = await _watchlistService.ToggleAsync(_currentUser.UserId.Value, movieId, notifyOnRelease, cancellationToken);
        TempData["SuccessMessage"] = result.IsInWatchlist
            ? "Đã thêm phim vào danh sách yêu thích."
            : "Đã xóa phim khỏi danh sách yêu thích.";

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateNotify(Guid movieId, bool notifyOnRelease, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        await _watchlistService.UpdateNotifyPreferenceAsync(_currentUser.UserId.Value, movieId, notifyOnRelease, cancellationToken);
        TempData["SuccessMessage"] = notifyOnRelease
            ? "Đã bật nhắc lịch khi phim mở bán vé."
            : "Đã tắt nhắc lịch mở bán vé cho phim này.";

        return RedirectToAction(nameof(Index));
    }
}
