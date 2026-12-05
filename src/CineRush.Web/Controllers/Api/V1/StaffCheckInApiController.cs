using Asp.Versioning;
using CineRush.Application.Admin;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Staff;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/staff")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
public sealed class StaffCheckInApiController : ControllerBase
{
    private readonly ITicketCheckInService _checkInService;
    private readonly IStaffOperationsService _staffOps;
    private readonly ICurrentUserService _currentUser;

    public StaffCheckInApiController(
        ITicketCheckInService checkInService,
        IStaffOperationsService staffOps,
        ICurrentUserService currentUser)
    {
        _checkInService = checkInService;
        _staffOps = staffOps;
        _currentUser = currentUser;
    }

    /// <summary>
    /// Validates a scanned QR payload ("CINERUSH|{code}|{hash}") or manual ticket code and marks the ticket CheckedIn.
    /// </summary>
    [HttpPost("checkin")]
    [ProducesResponseType(typeof(TicketCheckInResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketCheckInResultDto>> CheckIn(
        [FromBody] CheckInTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var staffId = _currentUser.UserId.Value;
        try
        {
            var result = await _checkInService.CheckInAsync(request, staffId, cancellationToken);
            await RecordCheckInSafeAsync(result.TicketId, null, result.TicketCode, staffId, true, null, cancellationToken);
            return Ok(result);
        }
        catch (Exception ex)
        {
            await RecordCheckInSafeAsync(null, null, request.QrPayloadOrCode ?? "UNKNOWN", staffId, false, ex.Message, cancellationToken);
            throw;
        }
    }

    [HttpGet("today-stats")]
    [ProducesResponseType(typeof(IReadOnlyCollection<StaffShowtimeCheckInStatDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<StaffShowtimeCheckInStatDto>>> GetTodayStats(CancellationToken cancellationToken)
        => Ok(await _staffOps.GetTodayShowtimeStatsAsync(cancellationToken));

    [HttpPost("pos/sell")]
    [ProducesResponseType(typeof(BookingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BookingDetailDto>> CounterPosSell(
        [FromBody] StaffPosSaleRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var booking = await _staffOps.CreateCounterPosSaleAsync(_currentUser.UserId.Value, request, cancellationToken);
        return Ok(booking);
    }

    private async Task RecordCheckInSafeAsync(
        Guid? ticketId,
        Guid? showtimeId,
        string ticketCode,
        Guid staffId,
        bool isSuccess,
        string? failureReason,
        CancellationToken ct)
    {
        try
        {
            await _staffOps.RecordCheckInAttemptAsync(ticketId, showtimeId, ticketCode, staffId, isSuccess, failureReason, ct);
        }
        catch
        {
            // Non-blocking audit log
        }
    }
}
