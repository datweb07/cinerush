using Asp.Versioning;
using CineRush.Application.Movies.DTOs;
using CineRush.Application.Movies.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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

    public MoviesApiController(IMovieCatalogService catalogService)
    {
        _catalogService = catalogService;
    }

    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResult<MovieSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<MovieSummaryDto>>> GetMovies(
        [FromQuery] MovieStatus? status,
        [FromQuery] string? search,
        [FromQuery] string? genre,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 12,
        CancellationToken cancellationToken = default)
    {
        var result = await _catalogService.GetMoviesAsync(status, search, genre, page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{movieId:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(MovieDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieDetailDto>> GetMovieDetail(
        Guid movieId,
        CancellationToken cancellationToken = default)
    {
        var detail = await _catalogService.GetMovieDetailAsync(movieId, cancellationToken);
        return Ok(detail);
    }
}
