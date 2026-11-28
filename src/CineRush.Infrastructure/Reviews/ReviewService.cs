using CineRush.Application.Common.Interfaces;
using CineRush.Application.Reviews;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Reviews;

public sealed class ReviewService : IReviewService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IValidator<UpsertReviewRequest> _validator;

    public ReviewService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        IValidator<UpsertReviewRequest> validator)
    {
        _db = db;
        _clock = clock;
        _validator = validator;
    }

    public async Task<MovieReviewsSummaryDto> GetMovieReviewsAsync(Guid movieId, CancellationToken cancellationToken = default)
    {
        var reviews = await (
            from r in _db.MovieReviews.AsNoTracking()
            join u in _db.Users.AsNoTracking() on r.UserId equals u.Id
            where r.MovieId == movieId
            orderby r.CreatedAt descending
            select new MovieReviewDto(
                r.Id,
                r.MovieId,
                r.UserId,
                u.FullName,
                r.Rating,
                r.Comment,
                r.CreatedAt,
                r.UpdatedAt)
        ).ToListAsync(cancellationToken);

        var avg = reviews.Count == 0 ? 0d : Math.Round(reviews.Average(r => r.Rating), 2);
        return new MovieReviewsSummaryDto(movieId, avg, reviews.Count, reviews);
    }

    public async Task<MovieReviewDto> UpsertReviewAsync(
        Guid movieId,
        Guid userId,
        UpsertReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        await _validator.ValidateAndThrowAsync(request, cancellationToken);

        var movieExists = await _db.Movies.AsNoTracking().AnyAsync(m => m.Id == movieId, cancellationToken);
        if (!movieExists)
            throw new DomainException("MOVIE_NOT_FOUND", "Movie not found.");

        var now = _clock.UtcNow;
        var existing = await _db.MovieReviews
            .FirstOrDefaultAsync(r => r.MovieId == movieId && r.UserId == userId, cancellationToken);

        if (existing is null)
        {
            existing = new MovieReview(movieId, userId, request.Rating, request.Comment);
            _db.MovieReviews.Add(existing);
        }
        else
        {
            existing.Update(request.Rating, request.Comment, now);
        }

        await _db.SaveChangesAsync(cancellationToken);

        var userName = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken) ?? "Customer";

        return new MovieReviewDto(
            existing.Id,
            existing.MovieId,
            existing.UserId,
            userName,
            existing.Rating,
            existing.Comment,
            existing.CreatedAt,
            existing.UpdatedAt);
    }
}
