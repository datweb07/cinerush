using CineRush.Application.Admin;
using CineRush.Application.Cinemas;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public sealed class CinemasController : Controller
{
    private readonly ICinemaCatalogService _cinemaService;
    private readonly ICmsAndSettingsService _settingsService;

    public CinemasController(ICinemaCatalogService cinemaService, ICmsAndSettingsService settingsService)
    {
        _cinemaService = cinemaService;
        _settingsService = settingsService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? city = null,
        double? lat = null,
        double? lng = null,
        CancellationToken cancellationToken = default)
    {
        var allCinemas = await _cinemaService.GetCinemasAsync(null, cancellationToken);
        var cities = allCinemas.Select(c => c.City).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c).ToArray();

        var effectiveCity = Request.Query.ContainsKey("city")
            ? city
            : Request.Cookies["cinerush_city"];

        var filtered = string.IsNullOrWhiteSpace(effectiveCity)
            ? allCinemas
            : await _cinemaService.GetCinemasAsync(effectiveCity, cancellationToken);

        if (lat.HasValue && lng.HasValue && lat.Value is >= -90 and <= 90 && lng.Value is >= -180 and <= 180)
        {
            filtered = filtered
                .Select(c => c.Latitude.HasValue && c.Longitude.HasValue
                    ? c with { DistanceKm = GeoDistanceHelper.HaversineKm(lat.Value, lng.Value, c.Latitude.Value, c.Longitude.Value) }
                    : c)
                .OrderBy(c => c.DistanceKm ?? double.MaxValue)
                .ThenBy(c => c.Name)
                .ToArray();
            ViewData["NearbySorted"] = true;
        }

        ViewData["SelectedCity"] = effectiveCity;
        ViewBag.Cities = cities;
        return View(filtered);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, DateOnly? date = null, CancellationToken cancellationToken = default)
    {
        var cinema = await _cinemaService.GetCinemaDetailAsync(id, date, cancellationToken);
        var cutoffRaw = await _settingsService.GetSettingAsync("Booking.OnlineSalesCutoffMinutes", cancellationToken);
        ViewData["OnlineSalesCutoffMinutes"] = int.TryParse(cutoffRaw, out var cutoff) && cutoff >= 0 ? cutoff : 15;
        ViewData["SelectedDate"] = date;
        return View(cinema);
    }

    [HttpPost("/preferences/city")]
    [ValidateAntiForgeryToken]
    public IActionResult SetCity(string? city, string? returnUrl = null)
    {
        var normalized = (city ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            Response.Cookies.Delete("cinerush_city");
        }
        else
        {
            Response.Cookies.Append("cinerush_city", normalized, new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddDays(30),
                HttpOnly = false,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps
            });
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        return RedirectToAction("Index", "Home");
    }
}
