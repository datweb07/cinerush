using CineRush.Application.Common.Interfaces;
using CineRush.Application.Staff;
using CineRush.Domain.Common;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CineRush.Infrastructure.Staff;

public sealed class TicketCheckInService : ITicketCheckInService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<TicketCheckInService> _logger;

    public TicketCheckInService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        ILogger<TicketCheckInService> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
    }

    public async Task<TicketCheckInResultDto> CheckInAsync(
        CheckInTicketRequest request,
        Guid staffUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.QrPayloadOrCode))
            throw new DomainException("TICKET_CODE_REQUIRED", "QR payload or ticket code is required.");

        var raw = request.QrPayloadOrCode.Trim();
        string ticketCode;
        string? providedHash = null;

        // Supports full QR payload "CINERUSH|{ticketCode}|{qrPayloadHash}" OR manual TicketCode
        if (raw.StartsWith("CINERUSH|", StringComparison.OrdinalIgnoreCase))
        {
            var parts = raw.Split('|', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3)
                throw new DomainException("TICKET_QR_INVALID", "Malformed CineRush QR code format.");

            ticketCode = parts[1].Trim().ToUpperInvariant();
            providedHash = parts[2].Trim().ToLowerInvariant();
        }
        else
        {
            ticketCode = raw.ToUpperInvariant();
        }

        var ticket = await _db.Tickets
            .Include(t => t.Booking).ThenInclude(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(t => t.Booking).ThenInclude(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(t => t.ShowtimeSeat).ThenInclude(ss => ss.Seat)
            .FirstOrDefaultAsync(t => t.TicketCode == ticketCode, cancellationToken);

        if (ticket is null)
            throw new DomainException("TICKET_NOT_FOUND", $"Ticket '{ticketCode}' was not found.");

        if (providedHash is not null &&
            !string.Equals(ticket.QrPayloadHash, providedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("TICKET_QR_TAMPERED", "QR cryptographic hash does not match ticket record.");
        }

        if (ticket.Booking.Status != BookingStatus.Confirmed)
            throw new DomainException("BOOKING_NOT_CONFIRMED", $"Cannot check in ticket for booking in status '{ticket.Booking.Status}'.");

        var now = _clock.UtcNow;
        ticket.CheckIn(staffUserId, now);
        await _db.SaveChangesAsync(cancellationToken);

        var customerName = await _db.Users.AsNoTracking()
            .Where(u => u.Id == ticket.Booking.UserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken) ?? "Guest";

        _logger.LogInformation("Staff {StaffId} checked in ticket {TicketCode} (Booking {BookingCode})",
            staffUserId, ticket.TicketCode, ticket.Booking.BookingCode);

        var idWarning = ticket.RequiresIdCheck
            ? $"CẢNH BÁO: Vé ưu đãi ({ticket.TicketCategoryCode}) - Vui lòng kiểm tra giấy tờ tùy thân / thẻ HSSV trước khi cho vào rạp!"
            : null;

        return new TicketCheckInResultDto(
            ticket.Id,
            ticket.TicketCode,
            ticket.Booking.BookingCode,
            ticket.Booking.Showtime.Movie.Title,
            ticket.Booking.Showtime.Auditorium.Cinema.Name,
            ticket.Booking.Showtime.Auditorium.Name,
            ticket.Booking.Showtime.StartsAt,
            ticket.ShowtimeSeat.Seat.SeatCode,
            customerName,
            ticket.Status,
            ticket.CheckedInAt!.Value,
            ticket.RequiresIdCheck,
            ticket.TicketCategoryCode,
            idWarning);
    }
}
