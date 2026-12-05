using Asp.Versioning;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Watchlist;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/watchlist")]
[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
[Produces("application/json")]
public sealed class WatchlistApiController : ControllerBase
{
    private readonly IWatchlistService _watchlistService;
    private readonly ICurrentUserService _currentUser;

    public WatchlistApiController(IWatchlistService watchlistService, ICurrentUserService currentUser)
    {
        _watchlistService = watchlistService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyCollection<WatchlistItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<WatchlistItemDto>>> GetWatchlist(CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        return Ok(await _watchlistService.GetUserWatchlistAsync(_currentUser.UserId.Value, cancellationToken));
    }

    [HttpPost("{movieId:guid}/toggle")]
    [ProducesResponseType(typeof(ToggleWatchlistResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<ToggleWatchlistResult>> Toggle(
        Guid movieId,
        [FromQuery] bool notifyOnRelease = true,
        CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        return Ok(await _watchlistService.ToggleAsync(_currentUser.UserId.Value, movieId, notifyOnRelease, cancellationToken));
    }

    [HttpPatch("{movieId:guid}/notify")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UpdateNotify(
        Guid movieId,
        [FromQuery] bool enabled,
        CancellationToken cancellationToken = default)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        await _watchlistService.UpdateNotifyPreferenceAsync(_currentUser.UserId.Value, movieId, enabled, cancellationToken);
        return NoContent();
    }
}
