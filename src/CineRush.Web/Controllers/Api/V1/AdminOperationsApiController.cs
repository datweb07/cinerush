using Asp.Versioning;
using CineRush.Application.Admin;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Constants;
using CineRush.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace CineRush.Web.Controllers.Api.V1;

public sealed record AdminCancelShowtimeRequest(
    string? Reason = null,
    DateTimeOffset? RescheduledStartsAt = null,
    bool ProcessSynchronously = false);

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/ops")]
[Authorize(Policy = AuthPolicies.RequireAdmin)]
[Produces("application/json")]
public sealed class AdminOperationsApiController : ControllerBase
{
    private readonly IAdminOperationsService _ops;
    private readonly ICmsAndSettingsService _cms;
    private readonly IAuditLogService _audit;
    private readonly ICurrentUserService _currentUser;
    private readonly IOutputCacheStore _outputCache;
    private readonly IShowtimeCancelledPublisher _showtimeCancelledPublisher;
    private readonly IShowtimeCancellationProcessor _showtimeCancellationProcessor;

    public AdminOperationsApiController(
        IAdminOperationsService ops,
        ICmsAndSettingsService cms,
        IAuditLogService audit,
        ICurrentUserService currentUser,
        IOutputCacheStore outputCache,
        IShowtimeCancelledPublisher showtimeCancelledPublisher,
        IShowtimeCancellationProcessor showtimeCancellationProcessor)
    {
        _ops = ops;
        _cms = cms;
        _audit = audit;
        _currentUser = currentUser;
        _outputCache = outputCache;
        _showtimeCancelledPublisher = showtimeCancelledPublisher;
        _showtimeCancellationProcessor = showtimeCancellationProcessor;
    }

    [HttpGet("dashboard")]
    public async Task<ActionResult<AdminEnhancedDashboardDto>> GetEnhancedDashboard(
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken ct = default)
    {
        return Ok(await _ops.GetEnhancedDashboardAsync(fromDate, toDate, ct));
    }

    [HttpGet("pricing-rules")]
    public async Task<ActionResult<IReadOnlyCollection<PricingRuleDto>>> GetPricingRules(CancellationToken ct = default)
        => Ok(await _ops.GetPricingRulesAsync(ct));

    [HttpPost("pricing-rules")]
    public async Task<ActionResult<PricingRuleDto>> CreatePricingRule([FromBody] CreatePricingRuleRequest request, CancellationToken ct = default)
    {
        var created = await _ops.CreatePricingRuleAsync(request, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "PricingRule.Create", "PricingRule", created.Id.ToString(),
            $"Tạo quy tắc giá '{created.Name}' (x{created.Multiplier}, {created.FlatAdjustment:+#,##0;-#,##0;0}đ)", cancellationToken: ct);
        return Ok(created);
    }

    [HttpPost("showtimes/bulk")]
    public async Task<ActionResult<BulkCreateShowtimesResult>> BulkCreateShowtimes([FromBody] BulkCreateShowtimesRequest request, CancellationToken ct = default)
    {
        var result = await _ops.BulkCreateShowtimesAsync(request, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Showtime.BulkCreate", "Showtime", request.MovieId.ToString(),
            $"Tạo hàng loạt {result.CreatedCount} suất chiếu (bỏ qua {result.SkippedOverlapCount} suất trùng giờ)", cancellationToken: ct);
        return Ok(result);
    }

    /// <summary>
    /// Cancels a showtime and triggers idempotent 100% bulk refund + notifications via RabbitMQ (or inline if ProcessSynchronously=true).
    /// </summary>
    [HttpPost("showtimes/{showtimeId:guid}/cancel")]
    public async Task<ActionResult<object>> CancelShowtimeBulk(
        Guid showtimeId,
        [FromBody] AdminCancelShowtimeRequest? request = null,
        CancellationToken ct = default)
    {
        var req = request ?? new AdminCancelShowtimeRequest();
        var msg = new ShowtimeCancelledMessage(
            Guid.NewGuid(),
            showtimeId,
            string.IsNullOrWhiteSpace(req.Reason) ? "Rạp hủy suất chiếu vì lý do vận hành." : req.Reason.Trim(),
            req.RescheduledStartsAt,
            _currentUser.UserId,
            DateTimeOffset.UtcNow);

        await _outputCache.EvictByTagAsync("movies", ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Showtime.CancelBulk", "Showtime", showtimeId.ToString(),
            $"Hủy suất chiếu và kích hoạt hoàn tiền 100%: {msg.Reason}", cancellationToken: ct);

        if (req.ProcessSynchronously)
        {
            var result = await _showtimeCancellationProcessor.ProcessAsync(msg, ct);
            return Ok(result);
        }

        await _showtimeCancelledPublisher.PublishShowtimeCancelledAsync(msg, ct);
        return Accepted(new { messageId = msg.MessageId, showtimeId, status = "Queued" });
    }

    [HttpGet("bookings/csv")]
    public async Task<IActionResult> ExportBookingsCsv(
        [FromQuery] string? search = null,
        [FromQuery] BookingStatus? status = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken ct = default)
    {
        var bytes = await _ops.ExportBookingsCsvAsync(search, status, fromDate, toDate, ct);
        return File(bytes, "text/csv; charset=utf-8", $"cinerush-bookings-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    [HttpGet("users")]
    public async Task<ActionResult<IReadOnlyCollection<AdminUserItemDto>>> GetUsers(
        [FromQuery] string? search = null,
        [FromQuery] string? role = null,
        CancellationToken ct = default)
        => Ok(await _ops.GetUsersAsync(search, role, 100, ct));

    [HttpPost("users/{userId:guid}/toggle-lock")]
    public async Task<ActionResult<object>> ToggleUserLock(Guid userId, CancellationToken ct = default)
    {
        var locked = await _ops.ToggleUserLockAsync(userId, _currentUser.UserId ?? Guid.Empty, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin",
            locked ? "User.Lock" : "User.Unlock", "User", userId.ToString(),
            locked ? $"Khóa tài khoản {userId}" : $"Mở khóa tài khoản {userId}", cancellationToken: ct);
        return Ok(new { userId, isLockedOut = locked });
    }

    [HttpGet("food")]
    public async Task<ActionResult<IReadOnlyCollection<AdminFoodItemDto>>> GetFoodItems(CancellationToken ct = default)
        => Ok(await _ops.GetAllFoodItemsAsync(ct));

    [HttpPost("food")]
    public async Task<ActionResult<AdminFoodItemDto>> CreateFoodItem([FromBody] AdminFoodItemRequest request, CancellationToken ct = default)
    {
        var created = await _ops.CreateFoodItemAsync(request, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "FoodItem.Create", "FoodItem", created.Id.ToString(),
            $"Thêm món F&B '{created.Name}' ({created.Price:N0}đ)", cancellationToken: ct);
        return Ok(created);
    }

    [HttpGet("audit-logs")]
    public async Task<ActionResult<IReadOnlyCollection<AuditLogDto>>> GetAuditLogs(
        [FromQuery] string? entityType = null,
        [FromQuery] string? search = null,
        [FromQuery] int take = 100,
        CancellationToken ct = default)
        => Ok(await _audit.GetLogsAsync(entityType, search, take, ct));

    [HttpGet("settings")]
    public async Task<ActionResult<IReadOnlyCollection<SystemSettingDto>>> GetSettings(CancellationToken ct = default)
        => Ok(await _cms.GetAllSettingsAsync(ct));

    [HttpPut("settings/{key}")]
    public async Task<IActionResult> UpdateSetting(string key, [FromBody] Dictionary<string, string> body, CancellationToken ct = default)
    {
        var val = body.GetValueOrDefault("value") ?? string.Empty;
        await _cms.UpdateSettingAsync(key, val, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Setting.Update", "SystemSetting", key,
            $"Cập nhật cấu hình {key} = {val}", cancellationToken: ct);
        return NoContent();
    }

    [HttpGet("reports/revenue-csv")]
    public async Task<IActionResult> ExportRevenueCsv(
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken ct = default)
    {
        var bytes = await _cms.ExportRevenueReportCsvAsync(fromDate, toDate, ct);
        return File(bytes, "text/csv; charset=utf-8", $"cinerush-revenue-report-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    [HttpPost("cms/banners")]
    public async Task<ActionResult<BannerDto>> CreateBanner([FromBody] CreateBannerRequest request, CancellationToken ct = default)
        => Ok(await _cms.CreateBannerAsync(request, ct));

    [HttpGet("review-reports")]
    public async Task<ActionResult<IReadOnlyCollection<ReviewReportItemDto>>> GetReviewReports([FromQuery] string? status = null, CancellationToken ct = default)
        => Ok(await _cms.GetReviewReportsAsync(status, ct));

    [HttpPost("review-reports/{reportId:guid}/resolve")]
    public async Task<IActionResult> ResolveReviewReport(Guid reportId, [FromQuery] bool hideReview = true, CancellationToken ct = default)
    {
        await _cms.ResolveReviewReportAsync(reportId, hideReview, ct);
        return NoContent();
    }
}
