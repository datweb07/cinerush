using System.Globalization;
using System.Text;
using CineRush.Application.Admin;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CineRush.Infrastructure.Admin;

public sealed class CmsAndSettingsService : ICmsAndSettingsService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ICacheService _cache;
    private readonly IEmailService _emailService;
    private readonly IAdminOperationsService _adminOps;
    private readonly ILogger<CmsAndSettingsService> _logger;

    public CmsAndSettingsService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        ICacheService cache,
        IEmailService emailService,
        IAdminOperationsService adminOps,
        ILogger<CmsAndSettingsService> logger)
    {
        _db = db;
        _clock = clock;
        _cache = cache;
        _emailService = emailService;
        _adminOps = adminOps;
        _logger = logger;
    }

    public async Task<IReadOnlyCollection<BannerDto>> GetBannersAsync(bool activeOnly = false, CancellationToken ct = default)
    {
        if (activeOnly)
        {
            return await _cache.GetOrCreateAsync(
                "cms:banners:active",
                async token => await QueryBannersAsync(true, token),
                TimeSpan.FromMinutes(5),
                ct);
        }

        return await QueryBannersAsync(false, ct);
    }

    private async Task<IReadOnlyCollection<BannerDto>> QueryBannersAsync(bool activeOnly, CancellationToken ct)
    {
        var q = _db.Banners.AsNoTracking().AsQueryable();
        if (activeOnly)
            q = q.Where(b => b.IsActive);

        return await q
            .OrderBy(b => b.SortOrder)
            .ThenByDescending(b => b.CreatedAt)
            .Select(b => new BannerDto(b.Id, b.Title, b.Subtitle, b.ImageUrl, b.LinkUrl, b.Placement, b.SortOrder, b.IsActive))
            .ToListAsync(ct);
    }

    public async Task<BannerDto> CreateBannerAsync(CreateBannerRequest request, CancellationToken ct = default)
    {
        var banner = new Banner(request.Title, request.Subtitle, request.ImageUrl, request.LinkUrl, request.Placement, request.SortOrder);
        _db.Banners.Add(banner);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync("cms:banners:active", ct);
        return new BannerDto(banner.Id, banner.Title, banner.Subtitle, banner.ImageUrl, banner.LinkUrl, banner.Placement, banner.SortOrder, banner.IsActive);
    }

    public async Task ToggleBannerAsync(Guid id, CancellationToken ct = default)
    {
        var banner = await _db.Banners.FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new DomainException("BANNER_NOT_FOUND", "Không tìm thấy banner.");
        banner.SetActive(!banner.IsActive, _clock.UtcNow);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync("cms:banners:active", ct);
    }

    public async Task DeleteBannerAsync(Guid id, CancellationToken ct = default)
    {
        var banner = await _db.Banners.FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new DomainException("BANNER_NOT_FOUND", "Không tìm thấy banner.");
        _db.Banners.Remove(banner);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync("cms:banners:active", ct);
    }

    public async Task<IReadOnlyCollection<CmsPageDto>> GetAllPagesAsync(CancellationToken ct = default)
    {
        return await _db.CmsPages.AsNoTracking()
            .OrderBy(p => p.Slug)
            .Select(p => new CmsPageDto(p.Id, p.Slug, p.Title, p.Content, p.IsPublished, p.UpdatedAt ?? p.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<CmsPageDto?> GetPageBySlugAsync(string slug, CancellationToken ct = default)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        return await _cache.GetOrCreateAsync(
            $"cms:page:{normalized}",
            async token => await _db.CmsPages.AsNoTracking()
                .Where(p => p.Slug == normalized && p.IsPublished)
                .Select(p => new CmsPageDto(p.Id, p.Slug, p.Title, p.Content, p.IsPublished, p.UpdatedAt ?? p.CreatedAt))
                .FirstOrDefaultAsync(token),
            TimeSpan.FromMinutes(10),
            ct);
    }

    public async Task<CmsPageDto> UpsertPageAsync(UpsertCmsPageRequest request, CancellationToken ct = default)
    {
        var normalized = request.Slug.Trim().ToLowerInvariant();
        var existing = await _db.CmsPages.FirstOrDefaultAsync(p => p.Slug == normalized, ct);
        var now = _clock.UtcNow;

        if (existing is null)
        {
            existing = new CmsPage(normalized, request.Title, request.Content, request.IsPublished);
            _db.CmsPages.Add(existing);
        }
        else
        {
            existing.Update(request.Title, request.Content, request.IsPublished, now);
        }

        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync($"cms:page:{normalized}", ct);
        return new CmsPageDto(existing.Id, existing.Slug, existing.Title, existing.Content, existing.IsPublished, existing.UpdatedAt ?? existing.CreatedAt);
    }

    public async Task<IReadOnlyCollection<FaqItemDto>> GetFaqsAsync(bool activeOnly = false, CancellationToken ct = default)
    {
        if (activeOnly)
        {
            return await _cache.GetOrCreateAsync(
                "cms:faqs:active",
                async token => await QueryFaqsAsync(true, token),
                TimeSpan.FromMinutes(10),
                ct);
        }

        return await QueryFaqsAsync(false, ct);
    }

    private async Task<IReadOnlyCollection<FaqItemDto>> QueryFaqsAsync(bool activeOnly, CancellationToken ct)
    {
        var q = _db.Faqs.AsNoTracking().AsQueryable();
        if (activeOnly)
            q = q.Where(f => f.IsActive);

        return await q
            .OrderBy(f => f.SortOrder)
            .ThenBy(f => f.Category)
            .Select(f => new FaqItemDto(f.Id, f.Category, f.Question, f.Answer, f.SortOrder, f.IsActive))
            .ToListAsync(ct);
    }

    public async Task<FaqItemDto> CreateFaqAsync(CreateFaqRequest request, CancellationToken ct = default)
    {
        var faq = new FaqItem(request.Category, request.Question, request.Answer, request.SortOrder);
        _db.Faqs.Add(faq);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync("cms:faqs:active", ct);
        return new FaqItemDto(faq.Id, faq.Category, faq.Question, faq.Answer, faq.SortOrder, faq.IsActive);
    }

    public async Task ToggleFaqAsync(Guid id, CancellationToken ct = default)
    {
        var faq = await _db.Faqs.FirstOrDefaultAsync(f => f.Id == id, ct)
            ?? throw new DomainException("FAQ_NOT_FOUND", "Không tìm thấy câu hỏi thường gặp.");
        faq.SetActive(!faq.IsActive, _clock.UtcNow);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync("cms:faqs:active", ct);
    }

    public async Task DeleteFaqAsync(Guid id, CancellationToken ct = default)
    {
        var faq = await _db.Faqs.FirstOrDefaultAsync(f => f.Id == id, ct)
            ?? throw new DomainException("FAQ_NOT_FOUND", "Không tìm thấy câu hỏi thường gặp.");
        _db.Faqs.Remove(faq);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync("cms:faqs:active", ct);
    }

    public async Task<ContactMessageDto> SubmitContactAsync(SubmitContactRequest request, CancellationToken ct = default)
    {
        var msg = new ContactMessage(request.FullName, request.Email, request.PhoneNumber, request.Subject, request.Message);
        _db.ContactMessages.Add(msg);
        await _db.SaveChangesAsync(ct);

        // Send acknowledgement email non-blockingly via HTTP email API
        try
        {
            var html = $"<p>Xin chào <strong>{System.Net.WebUtility.HtmlEncode(msg.FullName)}</strong>,</p>" +
                       $"<p>CineRush đã tiếp nhận liên hệ của bạn với tiêu đề: <em>{System.Net.WebUtility.HtmlEncode(msg.Subject)}</em>. Đội ngũ CSKH sẽ phản hồi trong thời gian sớm nhất.</p>";
            await _emailService.SendTransactionalEmailAsync(msg.Email, msg.FullName, "[CineRush] Đã tiếp nhận liên hệ của bạn", html, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send contact acknowledgement email for ContactMessageId={Id}", msg.Id);
        }

        return new ContactMessageDto(msg.Id, msg.FullName, msg.Email, msg.PhoneNumber, msg.Subject, msg.Message, msg.Status, msg.AdminReply, msg.CreatedAt, msg.RepliedAt);
    }

    public async Task<IReadOnlyCollection<ContactMessageDto>> GetContactMessagesAsync(string? status = null, CancellationToken ct = default)
    {
        var q = _db.ContactMessages.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
            q = q.Where(c => c.Status == status.Trim());

        return await q
            .OrderByDescending(c => c.CreatedAt)
            .Take(100)
            .Select(c => new ContactMessageDto(c.Id, c.FullName, c.Email, c.PhoneNumber, c.Subject, c.Message, c.Status, c.AdminReply, c.CreatedAt, c.RepliedAt))
            .ToListAsync(ct);
    }

    public async Task ReplyContactMessageAsync(Guid id, string reply, CancellationToken ct = default)
    {
        var msg = await _db.ContactMessages.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new DomainException("CONTACT_NOT_FOUND", "Không tìm thấy thư liên hệ.");

        msg.Reply(reply, _clock.UtcNow);
        await _db.SaveChangesAsync(ct);

        try
        {
            var html = $"<p>Xin chào <strong>{System.Net.WebUtility.HtmlEncode(msg.FullName)}</strong>,</p>" +
                       $"<p>Phản hồi từ CineRush cho yêu cầu <strong>{System.Net.WebUtility.HtmlEncode(msg.Subject)}</strong>:</p>" +
                       $"<blockquote style=\"border-left:3px solid #e50914;padding-left:12px;\">{System.Net.WebUtility.HtmlEncode(reply)}</blockquote>";
            await _emailService.SendTransactionalEmailAsync(msg.Email, msg.FullName, $"[CineRush] Phản hồi: {msg.Subject}", html, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send contact reply email for ContactMessageId={Id}", id);
        }
    }

    public async Task<IReadOnlyCollection<ReviewReportItemDto>> GetReviewReportsAsync(string? status = null, CancellationToken ct = default)
    {
        var query =
            from rr in _db.ReviewReports.AsNoTracking()
            join r in _db.MovieReviews.AsNoTracking() on rr.ReviewId equals r.Id
            join m in _db.Movies.AsNoTracking() on r.MovieId equals m.Id
            join reviewer in _db.Users.AsNoTracking() on r.UserId equals reviewer.Id
            join reporter in _db.Users.AsNoTracking() on rr.ReporterUserId equals reporter.Id
            where string.IsNullOrWhiteSpace(status) || rr.Status == status
            orderby rr.CreatedAt descending
            select new ReviewReportItemDto(
                rr.Id,
                r.Id,
                m.Id,
                m.Title,
                reviewer.FullName,
                r.Rating,
                r.Comment,
                r.IsHidden,
                reporter.FullName,
                rr.Reason,
                rr.Status,
                rr.CreatedAt);

        return await query.Take(100).ToListAsync(ct);
    }

    public async Task ResolveReviewReportAsync(Guid reportId, bool hideReview, CancellationToken ct = default)
    {
        var report = await _db.ReviewReports
            .Include(r => r.Review)
            .FirstOrDefaultAsync(r => r.Id == reportId, ct)
            ?? throw new DomainException("REPORT_NOT_FOUND", "Không tìm thấy báo cáo đánh giá.");

        var now = _clock.UtcNow;
        if (hideReview)
        {
            report.Review.SetHidden(true, now);
            report.Resolve("Actioned", now);
        }
        else
        {
            report.Resolve("Dismissed", now);
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyCollection<SystemSettingDto>> GetAllSettingsAsync(CancellationToken ct = default)
    {
        return await _cache.GetOrCreateAsync(
            "settings:all",
            async token => await _db.SystemSettings.AsNoTracking()
                .OrderBy(s => s.Group)
                .ThenBy(s => s.Key)
                .Select(s => new SystemSettingDto(s.Id, s.Key, s.Value, s.Group, s.Description, s.UpdatedAt ?? s.CreatedAt))
                .ToListAsync(token),
            TimeSpan.FromMinutes(5),
            ct);
    }

    public async Task<string?> GetSettingAsync(string key, CancellationToken ct = default)
    {
        var all = await GetAllSettingsAsync(ct);
        return all.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    public async Task UpdateSettingAsync(string key, string value, CancellationToken ct = default)
    {
        var setting = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct)
            ?? throw new DomainException("SETTING_NOT_FOUND", $"Không tìm thấy cấu hình '{key}'.");

        setting.UpdateValue(value, _clock.UtcNow);
        await _db.SaveChangesAsync(ct);
        await _cache.RemoveAsync("settings:all", ct);
    }

    public async Task<byte[]> ExportRevenueReportCsvAsync(DateOnly? fromDate = null, DateOnly? toDate = null, CancellationToken ct = default)
    {
        var dashboard = await _adminOps.GetEnhancedDashboardAsync(fromDate, toDate, ct);
        var sb = new StringBuilder();
        sb.AppendLine($"Bao cao doanh thu CineRush,{dashboard.FromDate:yyyy-MM-dd},{dashboard.ToDate:yyyy-MM-dd}");
        sb.AppendLine($"Tong doanh thu,{dashboard.PeriodRevenue.ToString("0", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"So don xac nhan,{dashboard.PeriodConfirmedBookings}");
        sb.AppendLine($"So ve da ban,{dashboard.PeriodTicketsSold}");
        sb.AppendLine($"Tang truong so voi ky truoc (%),{dashboard.RevenueGrowthPercent.ToString("0.0", CultureInfo.InvariantCulture)}");
        sb.AppendLine();
        sb.AppendLine("Ngay,So don,Doanh thu");
        foreach (var d in dashboard.RevenueByDay)
        {
            sb.AppendLine($"{d.DateLabel},{d.BookingsCount},{d.Revenue.ToString("0", CultureInfo.InvariantCulture)}");
        }

        sb.AppendLine();
        sb.AppendLine("Top Phim,So ve,Doanh thu");
        foreach (var m in dashboard.TopMovies)
        {
            sb.AppendLine($"\"{m.MovieTitle.Replace("\"", "\"\"")}\",{m.TicketsSold},{m.Revenue.ToString("0", CultureInfo.InvariantCulture)}");
        }

        sb.AppendLine();
        sb.AppendLine("Top Rap,So ve,Doanh thu");
        foreach (var c in dashboard.TopCinemas)
        {
            sb.AppendLine($"\"{c.CinemaName.Replace("\"", "\"\"")}\",{c.TicketsSold},{c.Revenue.ToString("0", CultureInfo.InvariantCulture)}");
        }

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(sb.ToString());
    }
}
