using CineRush.Application.Common.Interfaces;
using CineRush.Application.Loyalty;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
public sealed class LoyaltyController : Controller
{
    private readonly ILoyaltyService _loyaltyService;
    private readonly ICurrentUserService _currentUser;

    public LoyaltyController(ILoyaltyService loyaltyService, ICurrentUserService currentUser)
    {
        _loyaltyService = loyaltyService;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var summary = await _loyaltyService.GetSummaryAsync(_currentUser.UserId.Value, cancellationToken);
        return View(summary);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Redeem(int pointsCost, string? idempotencyKey = null, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            var key = string.IsNullOrWhiteSpace(idempotencyKey)
                ? Guid.NewGuid().ToString("N")
                : idempotencyKey.Trim();

            var result = await _loyaltyService.RedeemPointsForVoucherAsync(
                _currentUser.UserId.Value,
                pointsCost,
                key,
                cancellationToken);

            TempData["SuccessMessage"] = $"Đổi {result.PointsSpent:N0} điểm thành công! Mã ưu đãi {result.Voucher.Code} đã được lưu vào Ví voucher.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }
}
