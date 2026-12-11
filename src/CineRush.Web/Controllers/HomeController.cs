using System.Diagnostics;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Common.Localization;
using CineRush.Application.Movies.Interfaces;
using CineRush.Web.Models;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public class HomeController : Controller
{
    private readonly IMovieCatalogService _catalogService;
    private readonly IWebHostEnvironment _environment;
    private readonly IMessageLocalizer _localizer;

    public HomeController(
        IMovieCatalogService catalogService,
        IWebHostEnvironment environment,
        IMessageLocalizer localizer)
    {
        _catalogService = catalogService;
        _environment = environment;
        _localizer = localizer;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        var homeData = await _catalogService.GetHomePageDataAsync(cancellationToken);
        return View(homeData);
    }

    [HttpPost("/preferences/language")]
    [ValidateAntiForgeryToken]
    public IActionResult SetLanguage([FromForm] string culture, [FromForm] string? returnUrl)
    {
        var cultureCode = JsonMessageLocalizer.ToCultureCode(culture);
        Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(cultureCode)),
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                HttpOnly = false,
                Secure = Request.IsHttps
            });

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        return RedirectToAction(nameof(Index));
    }

    public IActionResult Privacy() => View();

    [HttpGet("/dev/styleguide")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult StyleGuide()
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        return View();
    }

    [HttpGet("/Home/StatusCode/{code:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult StatusCodePage(int code)
    {
        var originalPath = HttpContext.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath;
        var (title, description) = code switch
        {
            403 => (_localizer["error.code403Title"], _localizer["error.code403Desc"]),
            404 => (_localizer["error.code404Title"], _localizer["error.code404Desc"]),
            503 => (_localizer["error.code503Title"], _localizer["error.code503Desc"]),
            _ => (_localizer["error.genericTitle"], _localizer["error.genericDesc"])
        };

        Response.StatusCode = code;
        return View("StatusCode", new StatusCodeViewModel(code, title, description, originalPath));
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
