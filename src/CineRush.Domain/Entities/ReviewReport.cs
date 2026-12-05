using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class ReviewReport : BaseEntity
{
    public Guid ReviewId { get; private set; }
    public MovieReview Review { get; private set; } = null!;
    public Guid ReporterUserId { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Open";
    public DateTimeOffset? ResolvedAt { get; private set; }

    private ReviewReport() { }

    public ReviewReport(Guid reviewId, Guid reporterUserId, string reason)
    {
        if (reviewId == Guid.Empty)
            throw new DomainException("REPORT_REVIEW_REQUIRED", "Review is required.");
        if (reporterUserId == Guid.Empty)
            throw new DomainException("REPORT_USER_REQUIRED", "Reporter is required.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("REPORT_REASON_REQUIRED", "Vui lòng nhập lý do báo cáo.");

        ReviewId = reviewId;
        ReporterUserId = reporterUserId;
        Reason = reason.Trim();
        Status = "Open";
    }

    public void Resolve(string status, DateTimeOffset utcNow)
    {
        Status = status;
        ResolvedAt = utcNow;
        Touch(utcNow);
    }
}
