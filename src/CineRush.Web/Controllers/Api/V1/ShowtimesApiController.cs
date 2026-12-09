using Asp.Versioning;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/showtimes")]
[Produces("application/json")]
public sealed class ShowtimesApiController : ControllerBase
{
    private readonly IBookingService _bookingService;
    private readonly IRoomLayoutService _roomLayoutService;
    private readonly ICurrentUserService _currentUser;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public ShowtimesApiController(
        IBookingService bookingService,
        IRoomLayoutService roomLayoutService,
        ICurrentUserService currentUser,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        _bookingService = bookingService;
        _roomLayoutService = roomLayoutService;
        _currentUser = currentUser;
        _environment = environment;
        _configuration = configuration;
    }

    /// <summary>
    /// Returns static 3D room geometry and seat coordinates (no live seat availability) with Redis cache-aside, Output Cache, and ETag.
    /// </summary>
    [HttpGet("{showtimeId:guid}/room-layout")]
    [AllowAnonymous]
    [OutputCache(PolicyName = OutputCachePolicyNames.MoviesCatalog)]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(RoomLayoutDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomLayoutDto>> GetRoomLayout(
        Guid showtimeId,
        CancellationToken cancellationToken)
    {
        var layout = await _roomLayoutService.GetShowtimeRoomLayoutAsync(showtimeId, cancellationToken);
        var etag = $"\"aud-{layout.AuditoriumId:N}-v{layout.LayoutVersion}\"";
        Response.Headers[HeaderNames.ETag] = etag;
        Response.Headers[HeaderNames.CacheControl] = "public, max-age=300";

        var ifNoneMatch = Request.Headers[HeaderNames.IfNoneMatch].ToString();
        if (string.Equals(ifNoneMatch, etag, StringComparison.Ordinal))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return Ok(layout);
    }

    /// <summary>
    /// Returns the full seat map for a showtime using lazy expiry evaluation.
    /// </summary>
    [HttpGet("{showtimeId:guid}/seats")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(ShowtimeSeatMapDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ShowtimeSeatMapDto>> GetSeatMap(
        Guid showtimeId,
        CancellationToken cancellationToken)
    {
        var map = await _bookingService.GetShowtimeSeatMapAsync(showtimeId, _currentUser.UserId, cancellationToken);
        return Ok(map);
    }

    /// <summary>
    /// Temporarily holds 1..8 seats for 8 minutes using the configured (or X-Lock-Strategy header) concurrency strategy.
    /// </summary>
    [HttpPost("{showtimeId:guid}/holds")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType(typeof(HoldSeatsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<HoldSeatsResponse>> HoldSeats(
        Guid showtimeId,
        [FromBody] HoldSeatsRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        SeatLockStrategy? strategyOverride = null;
        var allowStrategyOverride =
            _environment.IsDevelopment() ||
            _configuration.GetValue<bool>("Features:AllowBenchmarkHeaders") ||
            User.IsInRole(AppRoles.Admin);

        var strategyHeader = Request.Headers["X-Lock-Strategy"].FirstOrDefault();
        if (allowStrategyOverride && !string.IsNullOrWhiteSpace(strategyHeader))
        {
            if (!Enum.TryParse<SeatLockStrategy>(strategyHeader, ignoreCase: true, out var parsed))
            {
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Invalid Lock Strategy",
                    detail: $"Unsupported X-Lock-Strategy '{strategyHeader}'. Valid values: {string.Join(", ", Enum.GetNames<SeatLockStrategy>())}.");
            }
            strategyOverride = parsed;
        }

        var response = await _bookingService.HoldSeatsAsync(
            showtimeId,
            request,
            _currentUser.UserId.Value,
            strategyOverride,
            cancellationToken);

        return Ok(response);
    }

    /// <summary>
    /// Releases currently held seats owned by the authenticated user.
    /// </summary>
    [HttpDelete("{showtimeId:guid}/holds")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ReleaseSeats(
        Guid showtimeId,
        [FromBody] ReleaseSeatsRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        await _bookingService.ReleaseSeatsAsync(showtimeId, request, _currentUser.UserId.Value, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Extends the authenticated user's active seat hold for a showtime once by the configured duration.
    /// </summary>
    [HttpPost("{showtimeId:guid}/holds/extend")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType(typeof(ExtendHoldResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExtendHoldResponse>> ExtendHoldOnce(
        Guid showtimeId,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var response = await _bookingService.ExtendHoldOnceAsync(showtimeId, _currentUser.UserId.Value, cancellationToken);
        return Ok(response);
    }

    /// <summary>
    /// Non-blocking check for overlapping confirmed bookings owned by the authenticated user.
    /// </summary>
    [HttpGet("{showtimeId:guid}/overlap-check")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(ShowtimeOverlapWarningDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ShowtimeOverlapWarningDto>> CheckOverlap(
        Guid showtimeId,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var warning = await _bookingService.CheckOverlappingShowtimesAsync(showtimeId, _currentUser.UserId.Value, cancellationToken);
        return Ok(warning);
    }

    /// <summary>
    /// Returns active ticket categories (Adult, Student/U22, Child, Senior, Member) with channel availability and ID-check requirements.
    /// </summary>
    [HttpGet("ticket-categories")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(IReadOnlyCollection<TicketCategoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<TicketCategoryDto>>> GetTicketCategories(
        [FromQuery] bool onlineOnly = false,
        CancellationToken cancellationToken = default)
    {
        var items = await _bookingService.GetTicketCategoriesAsync(onlineOnly, cancellationToken);
        return Ok(items);
    }

    /// <summary>
    /// Returns active tiered cancellation & refund policies configured by administrators.
    /// </summary>
    [HttpGet("cancellation-policies")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(IReadOnlyCollection<CancellationPolicyTierDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<CancellationPolicyTierDto>>> GetCancellationPolicies(
        CancellationToken cancellationToken = default)
    {
        var tiers = await _bookingService.GetCancellationPolicyTiersAsync(cancellationToken);
        return Ok(tiers);
    }
}
