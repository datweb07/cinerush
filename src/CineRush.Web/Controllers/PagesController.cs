using CineRush.Application.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

[AllowAnonymous]
public sealed class PagesController : Controller
{
    private readonly ICmsAndSettingsService _cms;

    public PagesController(ICmsAndSettingsService cms)
    {
        _cms = cms;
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
            await _cms.SubmitContactAsync(new SubmitContactRequest(fullName, email, phoneNumber, subject, message), ct);
            TempData["SuccessMessage"] = "Cảm ơn bạn đã liên hệ! Chúng tôi đã tiếp nhận yêu cầu và sẽ phản hồi qua email sớm nhất.";
            return RedirectToAction(nameof(Contact));
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return View();
        }
    }
}
