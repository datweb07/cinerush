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
        [FromQuery] double? lat = null,
        [FromQuery] double? lng = null,
        CancellationToken cancellationToken = default)
    {
        var cinemas = await _cinemaService.GetCinemasAsync(city, cancellationToken);
        if (lat.HasValue && lng.HasValue && lat.Value is >= -90 and <= 90 && lng.Value is >= -180 and <= 180)
        {
            cinemas = cinemas
                .Select(c => c.Latitude.HasValue && c.Longitude.HasValue
                    ? c with { DistanceKm = GeoDistanceHelper.HaversineKm(lat.Value, lng.Value, c.Latitude.Value, c.Longitude.Value) }
                    : c)
                .OrderBy(c => c.DistanceKm ?? double.MaxValue)
                .ThenBy(c => c.Name)
                .ToArray();
        }
        return Ok(cinemas);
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
