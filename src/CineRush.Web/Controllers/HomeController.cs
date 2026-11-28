using System.Diagnostics;
using CineRush.Application.Movies.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public class HomeController : Controller
{
    private readonly IMovieCatalogService _catalogService;

    public HomeController(IMovieCatalogService catalogService)
    {
        _catalogService = catalogService;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        var nowShowing = await _catalogService.GetMoviesAsync(
            MovieStatus.NowShowing, null, null, 1, 8, cancellationToken: cancellationToken);
        return View(nowShowing);
    }

    public IActionResult Privacy() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
