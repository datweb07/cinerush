using Asp.Versioning;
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
    private readonly ICurrentUserService _currentUser;

    public StaffCheckInApiController(ITicketCheckInService checkInService, ICurrentUserService currentUser)
    {
        _checkInService = checkInService;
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

        var result = await _checkInService.CheckInAsync(request, _currentUser.UserId.Value, cancellationToken);
        return Ok(result);
    }
}
