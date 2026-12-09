using CineRush.Application.Admin;
using CineRush.Application.Cinemas;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.Interfaces;
using CineRush.Application.Reviews;
using CineRush.Application.Watchlist;
using CineRush.Domain.Constants;
using CineRush.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public sealed class MoviesController : Controller
{
    private readonly IMovieCatalogService _catalogService;
    private readonly IMovieRecommendationService _recommendationService;
    private readonly IWatchlistService _watchlistService;
    private readonly IReviewService _reviewService;
    private readonly ICurrentUserService _currentUser;
    private readonly ICinemaCatalogService _cinemaService;
    private readonly ICmsAndSettingsService _settingsService;

    public MoviesController(
        IMovieCatalogService catalogService,
        IMovieRecommendationService recommendationService,
        IWatchlistService watchlistService,
        IReviewService reviewService,
        ICurrentUserService currentUser,
        ICinemaCatalogService cinemaService,
        ICmsAndSettingsService settingsService)
    {
        _catalogService = catalogService;
        _recommendationService = recommendationService;
        _watchlistService = watchlistService;
        _reviewService = reviewService;
        _currentUser = currentUser;
        _cinemaService = cinemaService;
        _settingsService = settingsService;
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
        string? timeOfDay = null,
        string? city = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        var effectiveCity = Request.Query.ContainsKey("city")
            ? city
            : Request.Cookies["cinerush_city"];

        ViewData["SelectedStatus"] = status;
        ViewData["Search"] = search;
        ViewData["Genre"] = genre;
        ViewData["RatingLabel"] = ratingLabel;
        ViewData["Language"] = language;
        ViewData["Format"] = format;
        ViewData["SortBy"] = sortBy;
        ViewData["TimeOfDay"] = timeOfDay;
        ViewData["SelectedCity"] = effectiveCity;

        ViewBag.FilterOptions = await _catalogService.GetFilterOptionsAsync(cancellationToken);
        var cinemas = await _cinemaService.GetCinemasAsync(null, cancellationToken);
        ViewBag.Cities = cinemas.Select(c => c.City).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c).ToArray();

        // When default sort ("newest" / null) and page == 1, also supply initial keyset cursor for "Xem thêm"
        var useKeysetLoadMore = string.IsNullOrWhiteSpace(sortBy) && page <= 1;
        if (useKeysetLoadMore)
        {
            var cursorPage = await _catalogService.GetMoviesByCursorAsync(
                status, search, genre, null, 12, cancellationToken: cancellationToken,
                ratingLabel: ratingLabel, language: language, format: format,
                timeOfDay: timeOfDay, city: effectiveCity);
            ViewData["NextCursor"] = cursorPage.NextCursor;
            ViewData["HasMore"] = cursorPage.HasMore;
        }

        var result = await _catalogService.GetMoviesAsync(
            status, search, genre, page, 12, cancellationToken: cancellationToken,
            ratingLabel: ratingLabel, language: language, format: format, sortBy: sortBy,
            timeOfDay: timeOfDay, city: effectiveCity);
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var movie = await _catalogService.GetMovieDetailAsync(id, cancellationToken: cancellationToken);
        await PopulateDetailExtrasAsync(movie.Id, cancellationToken);
        return View("Details", movie);
    }

    [HttpGet("/phim/{slug}")]
    public async Task<IActionResult> DetailsBySlug(string slug, CancellationToken cancellationToken = default)
    {
        var movie = await _catalogService.GetMovieDetailBySlugAsync(slug, cancellationToken: cancellationToken);
        await PopulateDetailExtrasAsync(movie.Id, cancellationToken);
        return View("Details", movie);
    }

    private async Task PopulateDetailExtrasAsync(Guid movieId, CancellationToken cancellationToken)
    {
        ViewBag.Reviews = await _reviewService.GetMovieReviewsAsync(movieId, cancellationToken);
        ViewBag.RecommendedMovies = await _recommendationService.GetRecommendedMoviesAsync(
            _currentUser.UserId,
            excludeMovieId: movieId,
            take: 4,
            cancellationToken: cancellationToken);
        ViewBag.IsInWatchlist = _currentUser.UserId.HasValue
            && await _watchlistService.IsInWatchlistAsync(_currentUser.UserId.Value, movieId, cancellationToken);
        var cutoffRaw = await _settingsService.GetSettingAsync("Booking.OnlineSalesCutoffMinutes", cancellationToken);
        ViewData["OnlineSalesCutoffMinutes"] = int.TryParse(cutoffRaw, out var cutoff) && cutoff >= 0 ? cutoff : 15;
        ViewData["SelectedCity"] = Request.Cookies["cinerush_city"];
    }

    [HttpPost]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReportReview(Guid id, Guid reviewId, string reason, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return RedirectToAction("Login", "Account");

        try
        {
            await _reviewService.ReportReviewAsync(reviewId, _currentUser.UserId.Value, reason, cancellationToken);
            TempData["SuccessMessage"] = "Đã gửi báo cáo đánh giá vi phạm để kiểm duyệt.";
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }

        return RedirectToAction(nameof(Details), new { id });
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
