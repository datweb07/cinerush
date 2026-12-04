using CineRush.Application.Cinemas;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public sealed class CinemasController : Controller
{
    private readonly ICinemaCatalogService _cinemaService;

    public CinemasController(ICinemaCatalogService cinemaService)
    {
        _cinemaService = cinemaService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? city = null, CancellationToken cancellationToken = default)
    {
        var allCinemas = await _cinemaService.GetCinemasAsync(null, cancellationToken);
        var cities = allCinemas.Select(c => c.City).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c).ToArray();
        var filtered = string.IsNullOrWhiteSpace(city)
            ? allCinemas
            : await _cinemaService.GetCinemasAsync(city, cancellationToken);

        ViewData["SelectedCity"] = city;
        ViewBag.Cities = cities;
        return View(filtered);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, DateOnly? date = null, CancellationToken cancellationToken = default)
    {
        var cinema = await _cinemaService.GetCinemaDetailAsync(id, date, cancellationToken);
        ViewData["SelectedDate"] = date;
        return View(cinema);
    }
}
