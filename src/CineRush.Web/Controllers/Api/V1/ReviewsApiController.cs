using Asp.Versioning;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Reviews;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/movies/{movieId:guid}/reviews")]
[Produces("application/json")]
public sealed class ReviewsApiController : ControllerBase
{
    private readonly IReviewService _reviewService;
    private readonly ICurrentUserService _currentUser;

    public ReviewsApiController(IReviewService reviewService, ICurrentUserService currentUser)
    {
        _reviewService = reviewService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(MovieReviewsSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MovieReviewsSummaryDto>> GetReviews(Guid movieId, CancellationToken cancellationToken)
    {
        return Ok(await _reviewService.GetMovieReviewsAsync(movieId, cancellationToken));
    }

    [HttpPost]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [ProducesResponseType(typeof(MovieReviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MovieReviewDto>> UpsertReview(
        Guid movieId,
        [FromBody] UpsertReviewRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        var review = await _reviewService.UpsertReviewAsync(movieId, _currentUser.UserId.Value, request, cancellationToken);
        return Ok(review);
    }

    [HttpPost("{reviewId:guid}/report")]
    [Authorize(Policy = AuthPolicies.RequireAuthenticated)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ReportReview(
        Guid movieId,
        Guid reviewId,
        [FromBody] ReportReviewRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.UserId.HasValue)
            return Unauthorized();

        await _reviewService.ReportReviewAsync(reviewId, _currentUser.UserId.Value, request.Reason, cancellationToken);
        return NoContent();
    }
}
