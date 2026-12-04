using Asp.Versioning;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/food")]
[Produces("application/json")]
[EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
public sealed class FoodApiController : ControllerBase
{
    private readonly IFoodCatalogService _foodService;

    public FoodApiController(IFoodCatalogService foodService)
    {
        _foodService = foodService;
    }

    [HttpGet]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MoviesCatalog)]
    [ProducesResponseType(typeof(IReadOnlyCollection<FoodItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<FoodItemDto>>> GetFoodMenu(CancellationToken cancellationToken = default)
    {
        return Ok(await _foodService.GetActiveFoodItemsAsync(cancellationToken));
    }
}
