using CineRush.Application.Common.Interfaces;
using CineRush.Application.Loyalty;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
public sealed class VouchersController : Controller
{
    private readonly ILoyaltyService _loyaltyService;
    private readonly ICurrentUserService _currentUser;

    public VouchersController(ILoyaltyService loyaltyService, ICurrentUserService currentUser)
    {
        _loyaltyService = loyaltyService;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string tab = "available", CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        var wallet = await _loyaltyService.GetUserVoucherWalletAsync(_currentUser.UserId.Value, cancellationToken);
        ViewData["SelectedTab"] = tab;
        return View(wallet);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Claim(string code, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            var claimed = await _loyaltyService.ClaimVoucherAsync(_currentUser.UserId.Value, code, cancellationToken);
            TempData["SuccessMessage"] = $"Đã lưu mã ưu đãi {claimed.Code} vào ví của bạn.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }
}
