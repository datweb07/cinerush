using CineRush.Application.Movies.Interfaces;
using CineRush.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public sealed class MoviesController : Controller
{
    private readonly IMovieCatalogService _catalogService;

    public MoviesController(IMovieCatalogService catalogService)
    {
        _catalogService = catalogService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        MovieStatus? status = null,
        string? search = null,
        string? genre = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["SelectedStatus"] = status;
        ViewData["Search"] = search;
        ViewData["Genre"] = genre;

        var result = await _catalogService.GetMoviesAsync(
            status, search, genre, page, 12, cancellationToken: cancellationToken);
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var movie = await _catalogService.GetMovieDetailAsync(id, cancellationToken: cancellationToken);
        return View(movie);
    }
}
