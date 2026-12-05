using Asp.Versioning;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Loyalty;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}")]
[Authorize(Policy = AuthPolicies.RequireAuthenticated)]
[Produces("application/json")]
public sealed class LoyaltyApiController : ControllerBase
{
    private readonly ILoyaltyService _loyaltyService;
    private readonly ICurrentUserService _currentUser;

    public LoyaltyApiController(ILoyaltyService loyaltyService, ICurrentUserService currentUser)
    {
        _loyaltyService = loyaltyService;
        _currentUser = currentUser;
    }

    [HttpGet("loyalty/summary")]
    [ProducesResponseType(typeof(LoyaltySummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LoyaltySummaryDto>> GetSummary(CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        return Ok(await _loyaltyService.GetSummaryAsync(_currentUser.UserId.Value, cancellationToken));
    }

    [HttpPost("loyalty/redeem")]
    [ProducesResponseType(typeof(RedeemPointsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RedeemPointsResponse>> RedeemPoints(
        [FromBody] RedeemPointsRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var key = string.IsNullOrWhiteSpace(idempotencyKey)
            ? Guid.NewGuid().ToString("N")
            : idempotencyKey.Trim();

        var result = await _loyaltyService.RedeemPointsForVoucherAsync(
            _currentUser.UserId.Value,
            request.PointsCost,
            key,
            cancellationToken);

        return Ok(result);
    }

    [HttpGet("vouchers/wallet")]
    [ProducesResponseType(typeof(IReadOnlyCollection<UserVoucherDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<UserVoucherDto>>> GetVoucherWallet(CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        return Ok(await _loyaltyService.GetUserVoucherWalletAsync(_currentUser.UserId.Value, cancellationToken));
    }

    [HttpPost("vouchers/claim")]
    [ProducesResponseType(typeof(UserVoucherDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<UserVoucherDto>> ClaimVoucher(
        [FromBody] ClaimVoucherRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var claimed = await _loyaltyService.ClaimVoucherAsync(_currentUser.UserId.Value, request.Code, cancellationToken);
        return Ok(claimed);
    }
}
