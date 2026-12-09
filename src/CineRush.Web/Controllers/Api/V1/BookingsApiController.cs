using Asp.Versioning;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/bookings")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
public sealed class BookingsApiController : ControllerBase
{
    private readonly IBookingService _bookingService;
    private readonly ICurrentUserService _currentUser;

    public BookingsApiController(IBookingService bookingService, ICurrentUserService currentUser)
    {
        _bookingService = bookingService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// Creates a pending booking from currently held seats (optional voucher). Protected by Idempotency-Key.
    /// </summary>
    [HttpPost]
    [Idempotent(Required = true)]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType(typeof(BookingDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<BookingDetailDto>> CreateBooking(
        [FromBody] CreateBookingRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var booking = await _bookingService.CreateBookingAsync(request, _currentUser.UserId.Value, cancellationToken);
        return CreatedAtAction(nameof(GetBookingById), new { version = "1.0", bookingId = booking.Id }, booking);
    }

    [HttpGet("me")]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(IReadOnlyCollection<BookingDetailDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<BookingDetailDto>>> GetMyBookings(CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var bookings = await _bookingService.GetUserBookingsAsync(_currentUser.UserId.Value, cancellationToken);
        return Ok(bookings);
    }

    [HttpGet("{bookingId:guid}")]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(BookingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BookingDetailDto>> GetBookingById(Guid bookingId, CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);
        var booking = await _bookingService.GetBookingByIdAsync(bookingId, _currentUser.UserId.Value, isStaffOrAdmin, cancellationToken);
        return Ok(booking);
    }

    [HttpPost("{bookingId:guid}/cancel")]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType(typeof(BookingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BookingDetailDto>> CancelBooking(Guid bookingId, CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var isAdmin = User.IsInRole(AppRoles.Admin);
        var booking = await _bookingService.CancelBookingAsync(bookingId, _currentUser.UserId.Value, isAdmin, cancellationToken);
        return Ok(booking);
    }

    /// <summary>
    /// Previews voucher discount for a given subtotal without redeeming the voucher.
    /// </summary>
    [HttpPost("preview-voucher")]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(PreviewVoucherResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PreviewVoucherResponse>> PreviewVoucher(
        [FromBody] PreviewVoucherRequest request,
        CancellationToken cancellationToken)
    {
        var preview = await _bookingService.PreviewVoucherAsync(request, cancellationToken);
        return Ok(preview);
    }

    /// <summary>
    /// Evaluates active vouchers against showtime/movie/cinema/category rules and suggests the best eligible voucher.
    /// </summary>
    [HttpPost("suggest-vouchers")]
    [EnableRateLimiting(RateLimitPolicies.ApiGlobal)]
    [ProducesResponseType(typeof(SuggestVouchersResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<SuggestVouchersResponse>> SuggestVouchers(
        [FromBody] SuggestVouchersRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        return Ok(await _bookingService.SuggestBestVouchersAsync(request, _currentUser.UserId.Value, cancellationToken));
    }

    [HttpPost("{bookingId:guid}/resend-email")]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResendTicketEmail(Guid bookingId, CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var isStaffOrAdmin = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Staff);
        await _bookingService.ResendTicketEmailAsync(bookingId, _currentUser.UserId.Value, isStaffOrAdmin, cancellationToken);
        return NoContent();
    }
}
