using Asp.Versioning;
using CineRush.Application.Admin;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace CineRush.Web.Controllers.Api.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}")]
[Produces("application/json")]
public sealed class Phase7OperationsApiController : ControllerBase
{
    private readonly IAdminPhase7Service _phase7;
    private readonly IBookingService _bookingService;
    private readonly IAuditLogService _audit;
    private readonly ICurrentUserService _currentUser;
    private readonly IOutputCacheStore _outputCache;

    public Phase7OperationsApiController(
        IAdminPhase7Service phase7,
        IBookingService bookingService,
        IAuditLogService audit,
        ICurrentUserService currentUser,
        IOutputCacheStore outputCache)
    {
        _phase7 = phase7;
        _bookingService = bookingService;
        _audit = audit;
        _currentUser = currentUser;
        _outputCache = outputCache;
    }

    [HttpPost("admin/ops/showtimes/{showtimeId:guid}/toggle-sales-lock")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<ActionResult<object>> ToggleSalesLock(Guid showtimeId, CancellationToken ct = default)
    {
        var locked = await _phase7.ToggleShowtimeSalesLockAsync(showtimeId, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Showtime.ToggleSalesLock", "Showtime", showtimeId.ToString(),
            locked ? "Khóa bán vé suất chiếu" : "Mở bán vé suất chiếu", cancellationToken: ct);
        return Ok(new { showtimeId, salesLocked = locked });
    }

    [HttpPost("admin/ops/showtimes/{showtimeId:guid}/close")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<IActionResult> CloseShowtime(Guid showtimeId, CancellationToken ct = default)
    {
        await _phase7.CloseShowtimeAsync(showtimeId, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Showtime.Close", "Showtime", showtimeId.ToString(),
            "Đóng suất chiếu hoàn tất", cancellationToken: ct);
        return NoContent();
    }

    [HttpPost("admin/ops/showtimes/copy-week")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<ActionResult<CopyWeekScheduleResult>> CopyWeekSchedule(
        [FromBody] CopyWeekScheduleRequest request,
        CancellationToken ct = default)
    {
        var res = await _phase7.CopyWeekScheduleAsync(request, ct);
        await _outputCache.EvictByTagAsync("movies", ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Showtime.CopyWeek", "Cinema", request.CinemaId.ToString(),
            $"Sao chép lịch tuần: tạo {res.CreatedShowtimes} suất, bỏ qua {res.SkippedConflicts} xung đột", cancellationToken: ct);
        return Ok(res);
    }

    [HttpGet("admin/ops/showtimes/{showtimeId:guid}/seat-blocks")]
    [Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
    public async Task<ActionResult<IReadOnlyCollection<SeatBlockDto>>> GetSeatBlocks(Guid showtimeId, CancellationToken ct = default)
        => Ok(await _phase7.GetActiveSeatBlocksAsync(showtimeId, ct));

    [HttpPost("admin/ops/showtimes/{showtimeId:guid}/seat-blocks")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<ActionResult<SeatBlockDto>> BlockSeat(
        Guid showtimeId,
        [FromBody] BlockSeatRequest request,
        CancellationToken ct = default)
    {
        var block = await _phase7.BlockSeatAsync(showtimeId, request, _currentUser.UserId, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Seat.Block", "SeatBlock", block.Id.ToString(),
            $"Chặn ghế {block.SeatCode} ({block.Reason})", cancellationToken: ct);
        return Ok(block);
    }

    [HttpDelete("admin/ops/seat-blocks/{blockId:guid}")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<IActionResult> UnblockSeat(Guid blockId, CancellationToken ct = default)
    {
        await _phase7.UnblockSeatAsync(blockId, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Seat.Unblock", "SeatBlock", blockId.ToString(),
            "Mở lại ghế bị chặn", cancellationToken: ct);
        return NoContent();
    }

    [HttpGet("admin/ops/reports/extended")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<ActionResult<ExtendedOperationsReportDto>> GetExtendedReport(
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] Guid? cinemaId = null,
        CancellationToken ct = default)
        => Ok(await _phase7.GetExtendedReportAsync(fromDate, toDate, cinemaId, ct));

    [HttpGet("admin/ops/reports/excel")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<IActionResult> ExportExtendedExcel(
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] Guid? cinemaId = null,
        CancellationToken ct = default)
    {
        var bytes = await _phase7.ExportExtendedReportCsvAsync(fromDate, toDate, cinemaId, ct);
        return File(bytes, "application/vnd.ms-excel; charset=utf-8", $"cinerush-report-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    [HttpPost("admin/ops/cinema-assignments")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<ActionResult<CinemaStaffAssignmentDto>> AssignStaff(
        [FromBody] AssignCinemaStaffRequest request,
        CancellationToken ct = default)
    {
        var res = await _phase7.AssignStaffToCinemaAsync(request, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "CinemaStaff.Assign", "CinemaStaffAssignment", res.Id.ToString(),
            $"Phân quyền {res.RoleScope} tại {res.CinemaName}", cancellationToken: ct);
        return Ok(res);
    }

    [HttpGet("admin/ops/cinema-assignments/{userId:guid}")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<ActionResult<IReadOnlyCollection<CinemaStaffAssignmentDto>>> GetAssignments(Guid userId, CancellationToken ct = default)
        => Ok(await _phase7.GetStaffAssignmentsAsync(userId, ct));

    [HttpPost("admin/ops/bookings/{bookingId:guid}/override-refund")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<ActionResult<object>> ManagerOverrideRefund(
        Guid bookingId,
        [FromBody] ManagerOverrideRefundRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainException("REFUND_REASON_REQUIRED", "Bắt buộc nhập lý do khi quản lý hoàn vé tại quầy.");

        var cancelled = await _bookingService.CancelBookingAsync(bookingId, _currentUser.UserId ?? Guid.Empty, isAdmin: true, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "admin", "Booking.ManagerOverrideRefund", "Booking", bookingId.ToString(),
            $"Quản lý hủy & hoàn tiền 100% đơn {cancelled.BookingCode}. Lý do: {request.Reason.Trim()}", cancellationToken: ct);
        return Ok(cancelled);
    }

    [HttpPost("staff/shifts/open")]
    [Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
    public async Task<ActionResult<CashShiftDto>> OpenShift([FromBody] OpenCashShiftRequest request, CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        return Ok(await _phase7.OpenShiftAsync(_currentUser.UserId.Value, request, ct));
    }

    [HttpPost("staff/shifts/{shiftId:guid}/close")]
    [Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
    public async Task<ActionResult<CashShiftDto>> CloseShift(Guid shiftId, [FromBody] CloseCashShiftRequest request, CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        var closed = await _phase7.CloseShiftAsync(shiftId, _currentUser.UserId.Value, request, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "staff", "PosShift.Close", "CashShift", shiftId.ToString(),
            $"Đóng ca POS: Thực đếm {closed.ActualCash:N0} đ / Kỳ vọng {closed.ExpectedCash:N0} đ (Chênh lệch {closed.Variance:+#,##0;-#,##0;0} đ)", cancellationToken: ct);
        return Ok(closed);
    }

    [HttpGet("staff/shifts/current")]
    [Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
    public async Task<ActionResult<CashShiftDto?>> GetCurrentShift(CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        return Ok(await _phase7.GetOpenShiftAsync(_currentUser.UserId.Value, ct));
    }

    [HttpPost("staff/tickets/reissue")]
    [Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
    public async Task<ActionResult<ReissuedTicketDto>> ReissueLostTicket([FromBody] ReissueTicketRequest request, CancellationToken ct = default)
    {
        if (!_currentUser.UserId.HasValue) return Unauthorized();
        var reissued = await _phase7.ReissueLostTicketAsync(request, _currentUser.UserId.Value, ct);
        await _audit.LogAsync(_currentUser.UserId, _currentUser.Email ?? "staff", "Ticket.Reissue", "Ticket", reissued.TicketId.ToString(),
            $"Phát lại vé mất {reissued.OldTicketCode} -> {reissued.NewTicketCode} (Ghế {reissued.SeatCode})", cancellationToken: ct);
        return Ok(reissued);
    }
}
