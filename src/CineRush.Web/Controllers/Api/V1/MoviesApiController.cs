using Asp.Versioning;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.DTOs;
using CineRush.Application.Movies.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/movies")]
[Produces("application/json")]
[EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
public sealed class MoviesApiController : ControllerBase
{
    private readonly IMovieCatalogService _catalogService;
    private readonly IMovieRecommendationService _recommendationService;
    private readonly ICurrentUserService _currentUser;

    public MoviesApiController(
        IMovieCatalogService catalogService,
        IMovieRecommendationService recommendationService,
        ICurrentUserService currentUser)
    {
        _catalogService = catalogService;
        _recommendationService = recommendationService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// Lists movies with Offset pagination, Redis Cache-Aside, Output Cache, filters, sorting, and FTS+pg_trgm search.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MoviesCatalog)]
    [ProducesResponseType(typeof(PagedResult<MovieSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<MovieSummaryDto>>> GetMovies(
        [FromQuery] MovieStatus? status,
        [FromQuery] string? search,
        [FromQuery] string? genre,
        [FromQuery] MovieSearchMode mode = MovieSearchMode.FtsTrgm,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 12,
        [FromQuery] bool bypassCache = false,
        [FromQuery] string? ratingLabel = null,
        [FromQuery] string? language = null,
        [FromQuery] string? format = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? timeOfDay = null,
        [FromQuery] string? city = null,
        CancellationToken cancellationToken = default)
    {
        var bypass = bypassCache || IsBypassHeaderSet();
        Response.Headers["X-Cache-Mode"] = bypass ? "bypass" : "cache-aside";

        var result = await _catalogService.GetMoviesAsync(
            status, search, genre, page, pageSize, mode, bypass, cancellationToken,
            ratingLabel, language, format, sortBy, timeOfDay, city);
        return Ok(result);
    }

    /// <summary>
    /// Lists movies with Keyset (Cursor) pagination for O(log N) performance on deep pages.
    /// </summary>
    [HttpGet("cursor")]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MoviesCatalog)]
    [ProducesResponseType(typeof(CursorPagedResult<MovieSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<CursorPagedResult<MovieSummaryDto>>> GetMoviesByCursor(
        [FromQuery] MovieStatus? status,
        [FromQuery] string? search,
        [FromQuery] string? genre,
        [FromQuery] MovieSearchMode mode = MovieSearchMode.FtsTrgm,
        [FromQuery] string? cursor = null,
        [FromQuery] int pageSize = 12,
        [FromQuery] bool bypassCache = false,
        [FromQuery] string? ratingLabel = null,
        [FromQuery] string? language = null,
        [FromQuery] string? format = null,
        [FromQuery] string? timeOfDay = null,
        [FromQuery] string? city = null,
        CancellationToken cancellationToken = default)
    {
        var bypass = bypassCache || IsBypassHeaderSet();
        Response.Headers["X-Cache-Mode"] = bypass ? "bypass" : "cache-aside";

        var result = await _catalogService.GetMoviesByCursorAsync(
            status, search, genre, cursor, pageSize, mode, bypass, cancellationToken,
            ratingLabel, language, format, timeOfDay, city);
        return Ok(result);
    }

    /// <summary>
    /// Autocomplete movie suggestions powered by PostgreSQL FTS + pg_trgm GIN indexes and Redis cache-aside.
    /// </summary>
    [HttpGet("suggest")]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MoviesCatalog)]
    [ProducesResponseType(typeof(IReadOnlyCollection<MovieSuggestionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<MovieSuggestionDto>>> SuggestMovies(
        [FromQuery] string? q,
        [FromQuery] int limit = 6,
        CancellationToken cancellationToken = default)
    {
        var suggestions = await _catalogService.SuggestMoviesAsync(q ?? string.Empty, limit, cancellationToken);
        return Ok(suggestions);
    }

    [HttpGet("filters")]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MoviesCatalog)]
    [ProducesResponseType(typeof(MovieFilterOptionsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MovieFilterOptionsDto>> GetFilterOptions(CancellationToken cancellationToken = default)
    {
        return Ok(await _catalogService.GetFilterOptionsAsync(cancellationToken));
    }

    /// <summary>
    /// Rule-based personalized movie recommendations (history + watchlist genres) backed by Redis cache-aside.
    /// </summary>
    [HttpGet("recommended")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyCollection<MovieSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<MovieSummaryDto>>> GetRecommendedMovies(
        [FromQuery] Guid? excludeMovieId = null,
        [FromQuery] int take = 6,
        CancellationToken cancellationToken = default)
    {
        var items = await _recommendationService.GetRecommendedMoviesAsync(
            _currentUser.UserId,
            excludeMovieId,
            take,
            cancellationToken);
        return Ok(items);
    }

    [HttpGet("{movieId:guid}")]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MovieDetail)]
    [ProducesResponseType(typeof(MovieDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieDetailDto>> GetMovieDetail(
        Guid movieId,
        [FromQuery] bool bypassCache = false,
        CancellationToken cancellationToken = default)
    {
        var bypass = bypassCache || IsBypassHeaderSet();
        Response.Headers["X-Cache-Mode"] = bypass ? "bypass" : "cache-aside";

        var detail = await _catalogService.GetMovieDetailAsync(movieId, bypass, cancellationToken);
        return Ok(detail);
    }

    [HttpGet("by-slug/{slug}")]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MovieDetail)]
    [ProducesResponseType(typeof(MovieDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieDetailDto>> GetMovieDetailBySlug(
        string slug,
        [FromQuery] bool bypassCache = false,
        CancellationToken cancellationToken = default)
    {
        var bypass = bypassCache || IsBypassHeaderSet();
        Response.Headers["X-Cache-Mode"] = bypass ? "bypass" : "cache-aside";

        var detail = await _catalogService.GetMovieDetailBySlugAsync(slug, bypass, cancellationToken);
        return Ok(detail);
    }

    private bool IsBypassHeaderSet() =>
        string.Equals(Request.Headers["X-Cache-Bypass"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);
}
