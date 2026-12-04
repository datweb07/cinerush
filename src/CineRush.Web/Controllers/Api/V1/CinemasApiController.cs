using Asp.Versioning;
using CineRush.Application.Cinemas;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/cinemas")]
[Produces("application/json")]
[EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
public sealed class CinemasApiController : ControllerBase
{
    private readonly ICinemaCatalogService _cinemaService;

    public CinemasApiController(ICinemaCatalogService cinemaService)
    {
        _cinemaService = cinemaService;
    }

    [HttpGet]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MoviesCatalog)]
    [ProducesResponseType(typeof(IReadOnlyCollection<CinemaListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<CinemaListItemDto>>> GetCinemas(
        [FromQuery] string? city = null,
        CancellationToken cancellationToken = default)
    {
        return Ok(await _cinemaService.GetCinemasAsync(city, cancellationToken));
    }

    [HttpGet("{cinemaId:guid}")]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MovieDetail)]
    [ProducesResponseType(typeof(CinemaDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CinemaDetailDto>> GetCinemaDetail(
        Guid cinemaId,
        [FromQuery] DateOnly? date = null,
        CancellationToken cancellationToken = default)
    {
        return Ok(await _cinemaService.GetCinemaDetailAsync(cinemaId, date, cancellationToken));
    }
}
