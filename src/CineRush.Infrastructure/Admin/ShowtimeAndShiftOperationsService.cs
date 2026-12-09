using System.Security.Cryptography;
using System.Text;
using CineRush.Application.Admin;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Admin;

public sealed class ShowtimeAndShiftOperationsService : IShowtimeAndShiftOperationsService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;

    public ShowtimeAndShiftOperationsService(CineRushDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<bool> ToggleShowtimeSalesLockAsync(Guid showtimeId, CancellationToken cancellationToken = default)
    {
        var showtime = await _db.Showtimes.FirstOrDefaultAsync(s => s.Id == showtimeId, cancellationToken)
            ?? throw new DomainException("SHOWTIME_NOT_FOUND", "Không tìm thấy suất chiếu.");

        showtime.SetSalesLocked(!showtime.SalesLocked, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return showtime.SalesLocked;
    }

    public async Task CloseShowtimeAsync(Guid showtimeId, CancellationToken cancellationToken = default)
    {
        var showtime = await _db.Showtimes.FirstOrDefaultAsync(s => s.Id == showtimeId, cancellationToken)
            ?? throw new DomainException("SHOWTIME_NOT_FOUND", "Không tìm thấy suất chiếu.");

        showtime.Close(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<CopyWeekScheduleResult> CopyWeekScheduleAsync(CopyWeekScheduleRequest request, CancellationToken cancellationToken = default)
    {
        var startUtc = new DateTimeOffset(request.SourceWeekStart.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var endUtc = startUtc.AddDays(7);

        var settings = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "Showtime.AdsMinutes" || s.Key == "Showtime.CleaningMinutes")
            .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var adsMin = settings.TryGetValue("Showtime.AdsMinutes", out var a) && int.TryParse(a, out var ap) ? ap : 15;
        var cleanMin = settings.TryGetValue("Showtime.CleaningMinutes", out var c) && int.TryParse(c, out var cp) ? cp : 15;

        var sourceShowtimes = await _db.Showtimes
            .AsNoTracking()
            .Include(s => s.Movie)
            .Include(s => s.Auditorium)
            .Where(s =>
                s.Auditorium.CinemaId == request.CinemaId &&
                s.Status == ShowtimeStatus.Scheduled &&
                s.StartsAt >= startUtc &&
                s.StartsAt < endUtc)
            .ToListAsync(cancellationToken);

        var targetStart = startUtc.AddDays(7);
        var targetEnd = endUtc.AddDays(7);
        var existingTarget = await _db.Showtimes
            .AsNoTracking()
            .Where(s =>
                s.Auditorium.CinemaId == request.CinemaId &&
                s.Status != ShowtimeStatus.Cancelled &&
                s.StartsAt >= targetStart.AddHours(-6) &&
                s.StartsAt <= targetEnd.AddHours(6))
            .Select(s => new { s.AuditoriumId, s.StartsAt, s.EndsAt })
            .ToListAsync(cancellationToken);

        var seatsByAuditorium = await _db.Seats
            .AsNoTracking()
            .Where(s => s.IsActive && s.Auditorium.CinemaId == request.CinemaId)
            .GroupBy(s => s.AuditoriumId)
            .ToDictionaryAsync(g => g.Key, g => g.ToList(), cancellationToken);

        var created = 0;
        var skipped = 0;

        foreach (var src in sourceShowtimes)
        {
            var newStart = src.StartsAt.AddDays(7);
            var newEnd = newStart.AddMinutes(src.Movie.DurationMinutes + adsMin + cleanMin);

            var overlaps = existingTarget.Any(e =>
                e.AuditoriumId == src.AuditoriumId &&
                e.StartsAt < newEnd &&
                e.EndsAt > newStart);

            if (overlaps)
            {
                skipped++;
                continue;
            }

            var clone = new Showtime(src.MovieId, src.AuditoriumId, newStart, newEnd, src.BasePrice);
            _db.Showtimes.Add(clone);

            if (seatsByAuditorium.TryGetValue(src.AuditoriumId, out var audSeats))
            {
                foreach (var seat in audSeats)
                {
                    _db.ShowtimeSeats.Add(new ShowtimeSeat(clone.Id, seat.Id, clone.CalculateSeatPrice(seat.SeatType)));
                }
            }

            existingTarget.Add(new { clone.AuditoriumId, clone.StartsAt, clone.EndsAt });
            created++;
        }

        if (created > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        return new CopyWeekScheduleResult(created, skipped);
    }

    public async Task<SeatBlockDto> BlockSeatAsync(
        Guid showtimeId,
        BlockSeatRequest request,
        Guid? actorUserId,
        CancellationToken cancellationToken = default)
    {
        var seat = await _db.ShowtimeSeats
            .AsNoTracking()
            .Include(ss => ss.Seat)
            .FirstOrDefaultAsync(ss => ss.Id == request.ShowtimeSeatId && ss.ShowtimeId == showtimeId, cancellationToken)
            ?? throw new DomainException("SEAT_NOT_FOUND", "Không tìm thấy ghế trong suất chiếu này.");

        if (seat.Status == ShowtimeSeatStatus.Sold)
            throw new DomainException("SEAT_ALREADY_SOLD", "Không thể chặn ghế đã bán cho khách.");

        var existing = await _db.SeatBlocks
            .FirstOrDefaultAsync(b => b.ShowtimeSeatId == request.ShowtimeSeatId && b.IsActive, cancellationToken);
        if (existing is not null)
        {
            return new SeatBlockDto(existing.Id, existing.ShowtimeId, existing.ShowtimeSeatId, seat.Seat.SeatCode, existing.Reason, existing.Notes, existing.IsActive, existing.CreatedAt);
        }

        var block = new SeatBlock(showtimeId, request.ShowtimeSeatId, request.Reason, request.Notes, actorUserId);
        _db.SeatBlocks.Add(block);
        await _db.SaveChangesAsync(cancellationToken);

        return new SeatBlockDto(block.Id, block.ShowtimeId, block.ShowtimeSeatId, seat.Seat.SeatCode, block.Reason, block.Notes, block.IsActive, block.CreatedAt);
    }

    public async Task UnblockSeatAsync(Guid blockId, CancellationToken cancellationToken = default)
    {
        var block = await _db.SeatBlocks.FirstOrDefaultAsync(b => b.Id == blockId, cancellationToken)
            ?? throw new DomainException("SEAT_BLOCK_NOT_FOUND", "Không tìm thấy bản ghi chặn ghế.");

        block.Release(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<SeatBlockDto>> GetActiveSeatBlocksAsync(Guid showtimeId, CancellationToken cancellationToken = default)
    {
        var blocks = await _db.SeatBlocks
            .AsNoTracking()
            .Where(b => b.ShowtimeId == showtimeId && b.IsActive)
            .Join(_db.ShowtimeSeats.Include(ss => ss.Seat),
                b => b.ShowtimeSeatId,
                ss => ss.Id,
                (b, ss) => new SeatBlockDto(b.Id, b.ShowtimeId, b.ShowtimeSeatId, ss.Seat.SeatCode, b.Reason, b.Notes, b.IsActive, b.CreatedAt))
            .ToListAsync(cancellationToken);

        return blocks;
    }

    public async Task<ExtendedOperationsReportDto> GetExtendedReportAsync(
        DateOnly? fromDate,
        DateOnly? toDate,
        Guid? cinemaId = null,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var from = fromDate ?? today.AddDays(-29);
        var to = toDate ?? today;

        var startUtc = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var endUtc = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var query = _db.Bookings
            .AsNoTracking()
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium)
            .Include(b => b.FoodItems)
            .Include(b => b.Tickets)
            .Where(b => b.CreatedAt >= startUtc && b.CreatedAt < endUtc);

        if (cinemaId.HasValue)
        {
            query = query.Where(b => b.Showtime.Auditorium.CinemaId == cinemaId.Value);
        }

        var bookings = await query.ToListAsync(cancellationToken);
        var confirmed = bookings.Where(b => b.Status == BookingStatus.Confirmed).ToList();
        var cancelled = bookings.Where(b => b.Status == BookingStatus.Cancelled).ToList();

        var totalRevenue = confirmed.Sum(b => b.TotalAmount);
        var foodRevenue = confirmed.SelectMany(b => b.FoodItems).Sum(f => f.LineTotal);
        var bookingsWithFood = confirmed.Count(b => b.FoodItems.Count > 0);
        var foodAttachRate = confirmed.Count == 0 ? 0.0 : Math.Round(bookingsWithFood * 100.0 / confirmed.Count, 1);

        var totalFinalized = confirmed.Count + cancelled.Count;
        var cancelRate = totalFinalized == 0 ? 0.0 : Math.Round(cancelled.Count * 100.0 / totalFinalized, 1);

        var voucherDiscount = confirmed.Sum(b => b.DiscountAmount);
        var vouchersUsed = confirmed.Count(b => b.VoucherId.HasValue);

        var byExperience = confirmed
            .GroupBy(b => b.Showtime.Auditorium.Experience ?? "Standard")
            .Select(g => new FormatRevenueRowDto(
                g.Key,
                g.Count(),
                g.Sum(b => b.Tickets.Count),
                g.Sum(b => b.TotalAmount)))
            .OrderByDescending(x => x.Revenue)
            .ToArray();

        return new ExtendedOperationsReportDto(
            from,
            to,
            totalRevenue,
            confirmed.Count,
            cancelled.Count,
            cancelRate,
            foodAttachRate,
            foodRevenue,
            voucherDiscount,
            vouchersUsed,
            byExperience);
    }

    public async Task<byte[]> ExportExtendedReportCsvAsync(
        DateOnly? fromDate,
        DateOnly? toDate,
        Guid? cinemaId = null,
        CancellationToken cancellationToken = default)
    {
        var report = await GetExtendedReportAsync(fromDate, toDate, cinemaId, cancellationToken);
        var sb = new StringBuilder();
        sb.AppendLine("DinhDang,SoDonXacNhan,SoVeBan,DoanhThuVND");
        foreach (var row in report.RevenueByExperience)
        {
            sb.AppendLine($"{row.Experience},{row.BookingsCount},{row.TicketsSold},{row.Revenue:0}");
        }
        sb.AppendLine();
        sb.AppendLine($"TongDoanhThu,{report.TotalRevenue:0}");
        sb.AppendLine($"DoanhThuFnB,{report.FoodRevenue:0}");
        sb.AppendLine($"TiLeDinhKemFnB(%),{report.FoodAttachRatePercent:0.0}");
        sb.AppendLine($"TiLeHuyVe(%),{report.CancellationRatePercent:0.0}");
        sb.AppendLine($"TongGiamGiaVoucher,{report.VoucherDiscountTotal:0}");

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        return [.. preamble, .. body];
    }

    public async Task<CinemaStaffAssignmentDto> AssignStaffToCinemaAsync(
        AssignCinemaStaffRequest request,
        CancellationToken cancellationToken = default)
    {
        var cinema = await _db.Cinemas.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CinemaId, cancellationToken)
            ?? throw new DomainException("CINEMA_NOT_FOUND", "Không tìm thấy rạp chiếu.");

        var existing = await _db.CinemaStaffAssignments
            .FirstOrDefaultAsync(a => a.UserId == request.UserId && a.CinemaId == request.CinemaId, cancellationToken);

        if (existing is not null)
            return new CinemaStaffAssignmentDto(existing.Id, existing.UserId, existing.CinemaId, cinema.Name, existing.RoleScope);

        var created = new CinemaStaffAssignment(request.UserId, request.CinemaId, request.RoleScope);
        _db.CinemaStaffAssignments.Add(created);
        await _db.SaveChangesAsync(cancellationToken);

        return new CinemaStaffAssignmentDto(created.Id, created.UserId, created.CinemaId, cinema.Name, created.RoleScope);
    }

    public async Task<IReadOnlyCollection<CinemaStaffAssignmentDto>> GetStaffAssignmentsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _db.CinemaStaffAssignments
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .Join(_db.Cinemas.AsNoTracking(),
                a => a.CinemaId,
                c => c.Id,
                (a, c) => new CinemaStaffAssignmentDto(a.Id, a.UserId, a.CinemaId, c.Name, a.RoleScope))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasCinemaAccessAsync(Guid userId, Guid cinemaId, bool isGlobalAdmin, CancellationToken cancellationToken = default)
    {
        if (isGlobalAdmin) return true;
        return await _db.CinemaStaffAssignments
            .AsNoTracking()
            .AnyAsync(a => a.UserId == userId && a.CinemaId == cinemaId, cancellationToken);
    }

    public async Task<CashShiftDto> OpenShiftAsync(Guid staffUserId, OpenCashShiftRequest request, CancellationToken cancellationToken = default)
    {
        var existingOpen = await _db.CashShifts
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.StaffUserId == staffUserId && s.Status == "Open", cancellationToken);
        if (existingOpen is not null)
            throw new DomainException("SHIFT_ALREADY_OPEN", "Bạn đang có một ca làm việc chưa đóng.");

        var shift = new CashShift(request.CinemaId, staffUserId, request.OpeningCash, _clock.UtcNow);
        _db.CashShifts.Add(shift);
        await _db.SaveChangesAsync(cancellationToken);
        return MapShift(shift);
    }

    public async Task<CashShiftDto> CloseShiftAsync(Guid shiftId, Guid staffUserId, CloseCashShiftRequest request, CancellationToken cancellationToken = default)
    {
        var shift = await _db.CashShifts.FirstOrDefaultAsync(s => s.Id == shiftId, cancellationToken)
            ?? throw new DomainException("SHIFT_NOT_FOUND", "Không tìm thấy ca làm việc.");

        if (shift.StaffUserId != staffUserId)
            throw new DomainException("SHIFT_FORBIDDEN", "Bạn không có quyền đóng ca làm việc của nhân viên khác.");

        shift.Close(request.ActualCash, request.Notes, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return MapShift(shift);
    }

    public async Task<CashShiftDto?> GetOpenShiftAsync(Guid staffUserId, CancellationToken cancellationToken = default)
    {
        var shift = await _db.CashShifts
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.StaffUserId == staffUserId && s.Status == "Open", cancellationToken);
        return shift is null ? null : MapShift(shift);
    }

    public async Task<ReissuedTicketDto> ReissueLostTicketAsync(
        ReissueTicketRequest request,
        Guid staffUserId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var code = (request.BookingCode ?? string.Empty).Trim().ToUpperInvariant();
        var booking = await _db.Bookings
            .Include(b => b.Tickets).ThenInclude(t => t.ShowtimeSeat).ThenInclude(ss => ss.Seat)
            .FirstOrDefaultAsync(b => b.BookingCode == code && b.Status == BookingStatus.Confirmed, cancellationToken)
            ?? throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy đơn vé đã xác nhận với mã này.");

        var owner = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == booking.UserId, cancellationToken);
        if (owner is null || !string.Equals(owner.Email, request.VerificationEmail?.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new DomainException("TICKET_REISSUE_VERIFICATION_FAILED", "Email xác minh không khớp với chủ đơn đặt vé.");

        var activeTicket = booking.Tickets.FirstOrDefault(t => t.Status == TicketStatus.Issued)
            ?? throw new DomainException("TICKET_NOT_REISSUABLE", "Không còn vé ở trạng thái chưa soát để phát lại.");

        var oldCode = activeTicket.TicketCode;
        var seatCode = activeTicket.ShowtimeSeat.Seat.SeatCode;
        activeTicket.Cancel(now);

        var newCode = $"TKT-{now:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}";
        var newHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{booking.Id:N}:{activeTicket.ShowtimeSeatId:N}:{newCode}"))).ToLowerInvariant();
        var replacement = new Ticket(
            booking.Id,
            activeTicket.ShowtimeSeatId,
            newCode,
            newHash,
            ticketCategoryCode: activeTicket.TicketCategoryCode,
            requiresIdCheck: activeTicket.RequiresIdCheck);

        _db.Tickets.Add(replacement);
        await _db.SaveChangesAsync(cancellationToken);

        return new ReissuedTicketDto(replacement.Id, oldCode, replacement.TicketCode, seatCode);
    }

    private static CashShiftDto MapShift(CashShift s) => new(
        s.Id,
        s.CinemaId,
        s.StaffUserId,
        s.OpenedAt,
        s.ClosedAt,
        s.OpeningCash,
        s.ExpectedCash,
        s.ActualCash,
        s.Variance,
        s.CardAndTransferTotal,
        s.WalletTotal,
        s.Status,
        s.Notes);
}
