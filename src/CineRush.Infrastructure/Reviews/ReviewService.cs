using CineRush.Application.Common.Interfaces;
using CineRush.Application.Reviews;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CineRush.Infrastructure.Reviews;

public sealed class ReviewService : IReviewService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IValidator<UpsertReviewRequest> _validator;
    private readonly IConfiguration _configuration;

    public ReviewService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        IValidator<UpsertReviewRequest> validator,
        IConfiguration configuration)
    {
        _db = db;
        _clock = clock;
        _validator = validator;
        _configuration = configuration;
    }

    public async Task<MovieReviewsSummaryDto> GetMovieReviewsAsync(Guid movieId, CancellationToken cancellationToken = default)
    {
        var reviews = await (
            from r in _db.MovieReviews.AsNoTracking()
            join u in _db.Users.AsNoTracking() on r.UserId equals u.Id
            where r.MovieId == movieId && !r.IsHidden
            orderby r.IsVerifiedViewer descending, r.CreatedAt descending
            select new MovieReviewDto(
                r.Id,
                r.MovieId,
                r.UserId,
                u.FullName,
                r.Rating,
                r.Comment,
                r.CreatedAt,
                r.UpdatedAt,
                r.IsVerifiedViewer)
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

        var hasConfirmedBooking = await _db.Bookings.AsNoTracking()
            .AnyAsync(b => b.UserId == userId && b.Status == BookingStatus.Confirmed && b.Showtime.MovieId == movieId, cancellationToken);

        var requireConfirmedBooking = _configuration.GetValue<bool>("Reviews:RequireConfirmedBooking");
        if (requireConfirmedBooking && !hasConfirmedBooking)
        {
            throw new DomainException(
                "REVIEW_VERIFIED_BOOKING_REQUIRED",
                "Chỉ khách hàng đã mua vé xem phim này mới có thể gửi đánh giá.");
        }

        var now = _clock.UtcNow;
        var existing = await _db.MovieReviews
            .FirstOrDefaultAsync(r => r.MovieId == movieId && r.UserId == userId, cancellationToken);

        if (existing is null)
        {
            existing = new MovieReview(movieId, userId, request.Rating, request.Comment, hasConfirmedBooking);
            _db.MovieReviews.Add(existing);
        }
        else
        {
            existing.Update(request.Rating, request.Comment, now, hasConfirmedBooking);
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
            existing.UpdatedAt,
            existing.IsVerifiedViewer);
    }

    public async Task ReportReviewAsync(
        Guid reviewId,
        Guid reporterUserId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var reviewExists = await _db.MovieReviews.AsNoTracking().AnyAsync(r => r.Id == reviewId, cancellationToken);
        if (!reviewExists)
            throw new DomainException("REVIEW_NOT_FOUND", "Không tìm thấy đánh giá cần báo cáo.");

        var alreadyReported = await _db.ReviewReports.AsNoTracking()
            .AnyAsync(rr => rr.ReviewId == reviewId && rr.ReporterUserId == reporterUserId, cancellationToken);
        if (alreadyReported)
            throw new DomainException("REVIEW_ALREADY_REPORTED", "Bạn đã báo cáo đánh giá này trước đó.");

        _db.ReviewReports.Add(new ReviewReport(reviewId, reporterUserId, reason));
        await _db.SaveChangesAsync(cancellationToken);
    }
}
