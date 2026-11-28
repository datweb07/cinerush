using Asp.Versioning;
using CineRush.Application.Admin;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.RequireAdmin)]
public sealed class AdminApiController : ControllerBase
{
    private readonly IAdminManagementService _adminService;
    private readonly IBookingService _bookingService;
    private readonly ICurrentUserService _currentUser;
    private readonly IOutputCacheStore _outputCache;

    public AdminApiController(
        IAdminManagementService adminService,
        IBookingService bookingService,
        ICurrentUserService currentUser,
        IOutputCacheStore outputCache)
    {
        _adminService = adminService;
        _bookingService = bookingService;
        _currentUser = currentUser;
        _outputCache = outputCache;
    }

    [HttpGet("dashboard")]
    [ProducesResponseType(typeof(AdminDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminDashboardDto>> GetDashboard([FromQuery] int days = 14, CancellationToken ct = default)
        => Ok(await _adminService.GetDashboardAnalyticsAsync(days, ct));

    [HttpGet("movies")]
    public async Task<ActionResult<IReadOnlyCollection<AdminMovieListItemDto>>> GetMovies(CancellationToken ct = default)
        => Ok(await _adminService.GetMoviesAsync(ct));

    [HttpPost("movies")]
    [ProducesResponseType(typeof(AdminMovieListItemDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<AdminMovieListItemDto>> CreateMovie([FromBody] AdminMovieRequest request, CancellationToken ct = default)
    {
        var created = await _adminService.CreateMovieAsync(request, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        return Created($"/api/v1/movies/{created.Id}", created);
    }

    [HttpPut("movies/{movieId:guid}")]
    public async Task<ActionResult<AdminMovieListItemDto>> UpdateMovie(Guid movieId, [FromBody] AdminMovieRequest request, CancellationToken ct = default)
    {
        var updated = await _adminService.UpdateMovieAsync(movieId, request, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        return Ok(updated);
    }

    [HttpPost("movies/{movieId:guid}/poster")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> UploadPoster(Guid movieId, IFormFile file, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new ProblemDetails { Title = "Empty File", Detail = "Please provide an image file." });

        await using var stream = file.OpenReadStream();
        var url = await _adminService.UploadMoviePosterAsync(movieId, stream, file.FileName, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        return Ok(new { movieId, posterUrl = url });
    }

    [HttpDelete("movies/{movieId:guid}")]
    public async Task<IActionResult> DeleteMovie(Guid movieId, CancellationToken ct = default)
    {
        await _adminService.DeleteMovieAsync(movieId, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        return NoContent();
    }

    [HttpGet("cinemas")]
    public async Task<ActionResult<IReadOnlyCollection<CinemaWithAuditoriumsDto>>> GetCinemas(CancellationToken ct = default)
        => Ok(await _adminService.GetCinemasAsync(ct));

    [HttpPost("cinemas")]
    public async Task<ActionResult<CinemaWithAuditoriumsDto>> CreateCinema([FromBody] CreateCinemaRequest request, CancellationToken ct = default)
        => Created("/api/v1/admin/cinemas", await _adminService.CreateCinemaAsync(request, ct));

    [HttpPost("auditoriums")]
    public async Task<ActionResult<AuditoriumSummaryDto>> CreateAuditorium([FromBody] CreateAuditoriumRequest request, CancellationToken ct = default)
        => Created("/api/v1/admin/cinemas", await _adminService.CreateAuditoriumAsync(request, ct));

    [HttpGet("auditoriums/{auditoriumId:guid}/seats")]
    public async Task<ActionResult<AuditoriumSeatLayoutDto>> GetSeatLayout(Guid auditoriumId, CancellationToken ct = default)
        => Ok(await _adminService.GetSeatLayoutAsync(auditoriumId, ct));

    [HttpPut("auditoriums/{auditoriumId:guid}/seats")]
    public async Task<ActionResult<AuditoriumSeatLayoutDto>> UpdateSeatLayout(
        Guid auditoriumId,
        [FromBody] UpdateSeatLayoutRequest request,
        CancellationToken ct = default)
        => Ok(await _adminService.UpdateSeatLayoutAsync(auditoriumId, request, ct));

    [HttpGet("showtimes")]
    public async Task<ActionResult<IReadOnlyCollection<AdminShowtimeDto>>> GetShowtimes(CancellationToken ct = default)
        => Ok(await _adminService.GetShowtimesAsync(ct));

    [HttpPost("showtimes")]
    public async Task<ActionResult<AdminShowtimeDto>> CreateShowtime([FromBody] CreateShowtimeRequest request, CancellationToken ct = default)
    {
        var created = await _adminService.CreateShowtimeAsync(request, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        return Created($"/api/v1/showtimes/{created.Id}/seats", created);
    }

    [HttpPost("showtimes/{showtimeId:guid}/cancel")]
    public async Task<IActionResult> CancelShowtime(Guid showtimeId, CancellationToken ct = default)
    {
        await _adminService.CancelShowtimeAsync(showtimeId, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        return NoContent();
    }

    [HttpGet("vouchers")]
    public async Task<ActionResult<IReadOnlyCollection<AdminVoucherDto>>> GetVouchers(CancellationToken ct = default)
        => Ok(await _adminService.GetVouchersAsync(ct));

    [HttpPost("vouchers")]
    public async Task<ActionResult<AdminVoucherDto>> CreateVoucher([FromBody] CreateVoucherRequest request, CancellationToken ct = default)
        => Created("/api/v1/admin/vouchers", await _adminService.CreateVoucherAsync(request, ct));

    [HttpPost("vouchers/{voucherId:guid}/toggle")]
    public async Task<ActionResult<AdminVoucherDto>> ToggleVoucher(Guid voucherId, CancellationToken ct = default)
        => Ok(await _adminService.ToggleVoucherActiveAsync(voucherId, ct));

    [HttpGet("bookings")]
    public async Task<ActionResult<IReadOnlyCollection<BookingDetailDto>>> GetRecentBookings([FromQuery] int limit = 50, CancellationToken ct = default)
        => Ok(await _adminService.GetRecentBookingsAsync(limit, ct));

    /// <summary>
    /// Admin mock refund &amp; cancellation (bypasses 2-hour customer notice, refunds payment, cancels tickets, releases seats).
    /// </summary>
    [HttpPost("bookings/{bookingId:guid}/refund")]
    public async Task<ActionResult<BookingDetailDto>> RefundBooking(Guid bookingId, CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var refunded = await _bookingService.CancelBookingAsync(bookingId, _currentUser.UserId.Value, isAdmin: true, ct);
        return Ok(refunded);
    }
}
