using FluentValidation;

namespace CineRush.Application.Reviews;

public sealed record MovieReviewDto(
    Guid Id,
    Guid MovieId,
    Guid UserId,
    string UserName,
    int Rating,
    string Comment,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    bool IsVerifiedViewer = false);

public sealed record MovieReviewsSummaryDto(
    Guid MovieId,
    double AverageRating,
    int TotalReviews,
    IReadOnlyCollection<MovieReviewDto> Reviews);

public sealed record UpsertReviewRequest(int Rating, string Comment);

public sealed record ReportReviewRequest(string Reason);

public interface IReviewService
{
    Task<MovieReviewsSummaryDto> GetMovieReviewsAsync(Guid movieId, CancellationToken cancellationToken = default);
    Task<MovieReviewDto> UpsertReviewAsync(Guid movieId, Guid userId, UpsertReviewRequest request, CancellationToken cancellationToken = default);
    Task ReportReviewAsync(Guid reviewId, Guid reporterUserId, string reason, CancellationToken cancellationToken = default);
}

public sealed class UpsertReviewRequestValidator : AbstractValidator<UpsertReviewRequest>
{
    public UpsertReviewRequestValidator()
    {
        RuleFor(x => x.Rating).InclusiveBetween(1, 5).WithMessage("Rating must be between 1 and 5 stars.");
        RuleFor(x => x.Comment).MaximumLength(2000).WithMessage("Comment must not exceed 2000 characters.");
    }
}
