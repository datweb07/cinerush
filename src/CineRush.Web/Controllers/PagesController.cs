using CineRush.Application.Account;
using CineRush.Application.Admin;
using CineRush.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

[AllowAnonymous]
public sealed class PagesController : Controller
{
    private readonly ICmsAndSettingsService _cms;
    private readonly IAccountPrivacyAndSupportService _support;
    private readonly ICurrentUserService _currentUser;

    public PagesController(
        ICmsAndSettingsService cms,
        IAccountPrivacyAndSupportService support,
        ICurrentUserService currentUser)
    {
        _cms = cms;
        _support = support;
        _currentUser = currentUser;
    }

    [HttpGet("/trang/{slug}")]
    public async Task<IActionResult> Show(string slug, CancellationToken ct = default)
    {
        var page = await _cms.GetPageBySlugAsync(slug, ct);
        if (page is null)
            return NotFound();

        return View(page);
    }

    [HttpGet("/faq")]
    public async Task<IActionResult> Faq(CancellationToken ct = default)
    {
        var faqs = await _cms.GetFaqsAsync(activeOnly: true, ct);
        return View(faqs);
    }

    [HttpGet("/lien-he")]
    public IActionResult Contact() => View();

    [HttpPost("/lien-he")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Contact(
        string fullName,
        string email,
        string? phoneNumber,
        string subject,
        string message,
        CancellationToken ct = default)
    {
        try
        {
            var ticket = await _support.CreateSupportTicketAsync(
                new CreateSupportTicketRequest(fullName, email, phoneNumber, subject, message),
                _currentUser.UserId,
                ct);
            TempData["SuccessMessage"] = $"Cảm ơn bạn đã liên hệ! Mã yêu cầu hỗ trợ của bạn là {ticket.TicketCode} (Trạng thái: Mới tiếp nhận).";
            return RedirectToAction(nameof(Contact));
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return View();
        }
    }
}
