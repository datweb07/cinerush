using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.Interfaces;
using CineRush.Application.Reviews;
using CineRush.Domain.Constants;
using CineRush.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public sealed class MoviesController : Controller
{
    private readonly IMovieCatalogService _catalogService;
    private readonly IReviewService _reviewService;
    private readonly ICurrentUserService _currentUser;

    public MoviesController(
        IMovieCatalogService catalogService,
        IReviewService reviewService,
        ICurrentUserService currentUser)
    {
        _catalogService = catalogService;
        _reviewService = reviewService;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        MovieStatus? status = null,
        string? search = null,
        string? genre = null,
        string? ratingLabel = null,
        string? language = null,
        string? format = null,
        string? sortBy = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["SelectedStatus"] = status;
        ViewData["Search"] = search;
        ViewData["Genre"] = genre;
        ViewData["RatingLabel"] = ratingLabel;
        ViewData["Language"] = language;
        ViewData["Format"] = format;
        ViewData["SortBy"] = sortBy;

        ViewBag.FilterOptions = await _catalogService.GetFilterOptionsAsync(cancellationToken);

        // When default sort ("newest" / null) and page == 1, also supply initial keyset cursor for "Xem thêm"
        var useKeysetLoadMore = string.IsNullOrWhiteSpace(sortBy) && page <= 1;
        if (useKeysetLoadMore)
        {
            var cursorPage = await _catalogService.GetMoviesByCursorAsync(
                status, search, genre, null, 12, cancellationToken: cancellationToken,
                ratingLabel: ratingLabel, language: language, format: format);
            ViewData["NextCursor"] = cursorPage.NextCursor;
            ViewData["HasMore"] = cursorPage.HasMore;
        }

        var result = await _catalogService.GetMoviesAsync(
            status, search, genre, page, 12, cancellationToken: cancellationToken,
            ratingLabel: ratingLabel, language: language, format: format, sortBy: sortBy);
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var movie = await _catalogService.GetMovieDetailAsync(id, cancellationToken: cancellationToken);
        ViewBag.Reviews = await _reviewService.GetMovieReviewsAsync(movie.Id, cancellationToken);
        return View("Details", movie);
    }

    [HttpGet("/phim/{slug}")]
    public async Task<IActionResult> DetailsBySlug(string slug, CancellationToken cancellationToken = default)
    {
        var movie = await _catalogService.GetMovieDetailBySlugAsync(slug, cancellationToken: cancellationToken);
        ViewBag.Reviews = await _reviewService.GetMovieReviewsAsync(movie.Id, cancellationToken);
        return View("Details", movie);
    }

    [HttpPost]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitReview(Guid id, int rating, string comment, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            await _reviewService.UpsertReviewAsync(id, _currentUser.UserId.Value, new UpsertReviewRequest(rating, comment ?? string.Empty), cancellationToken);
            TempData["SuccessMessage"] = "Cảm ơn bạn! Đánh giá của bạn đã được lưu.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
