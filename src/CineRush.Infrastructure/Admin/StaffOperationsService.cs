using CineRush.Application.Admin;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Admin;

public sealed class StaffOperationsService : IStaffOperationsService
{
    private readonly CineRushDbContext _db;
    private readonly IBookingService _bookingService;
    private readonly IDateTimeProvider _clock;

    public StaffOperationsService(
        CineRushDbContext db,
        IBookingService bookingService,
        IDateTimeProvider clock)
    {
        _db = db;
        _bookingService = bookingService;
        _clock = clock;
    }

    public async Task<IReadOnlyCollection<StaffShowtimeCheckInStatDto>> GetTodayShowtimeStatsAsync(CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var windowStart = now.AddHours(-6);
        var windowEnd = now.AddHours(30);

        var showtimes = await _db.Showtimes.AsNoTracking()
            .Where(s => s.Status == ShowtimeStatus.Scheduled && s.StartsAt >= windowStart && s.StartsAt <= windowEnd)
            .OrderBy(s => s.StartsAt)
            .Take(20)
            .Select(s => new
            {
                s.Id,
                MovieTitle = s.Movie.Title,
                CinemaName = s.Auditorium.Cinema.Name,
                AuditoriumName = s.Auditorium.Name,
                s.StartsAt,
                TotalSeats = s.ShowtimeSeats.Count,
                SoldSeats = s.ShowtimeSeats.Count(ss => ss.Status == ShowtimeSeatStatus.Sold),
                CheckedInTickets = _db.Tickets.Count(t => t.Booking.ShowtimeId == s.Id && t.Status == TicketStatus.CheckedIn)
            })
            .ToListAsync(ct);

        return showtimes.Select(s => new StaffShowtimeCheckInStatDto(
            s.Id,
            s.MovieTitle,
            s.CinemaName,
            s.AuditoriumName,
            s.StartsAt,
            s.TotalSeats,
            s.SoldSeats,
            s.CheckedInTickets,
            Math.Max(0, s.SoldSeats - s.CheckedInTickets)))
            .ToArray();
    }

    public async Task RecordCheckInAttemptAsync(
        Guid? ticketId,
        Guid? showtimeId,
        string ticketCode,
        Guid staffUserId,
        bool isSuccess,
        string? failureReason,
        CancellationToken ct = default)
    {
        _db.TicketCheckIns.Add(new TicketCheckIn(
            ticketId,
            showtimeId,
            ticketCode,
            staffUserId,
            isSuccess,
            failureReason,
            _clock.UtcNow));
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Counter POS ticket sale that reuses the exact same ISeatHoldStrategy + IBookingService pipeline
    /// (atomic seat hold, double-booking prevention, real-time SignalR seat updates, and QR ticket generation).
    /// </summary>
    public async Task<BookingDetailDto> CreateCounterPosSaleAsync(
        Guid staffUserId,
        StaffPosSaleRequest request,
        CancellationToken ct = default)
    {
        if (request.ShowtimeSeatIds is null || request.ShowtimeSeatIds.Count == 0)
            throw new DomainException("POS_SEATS_REQUIRED", "Vui lòng chọn ít nhất 1 ghế để bán tại quầy.");

        var method = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "POS-Cash" : request.PaymentMethod.Trim();

        // 1. Atomic seat hold through existing ISeatHoldStrategy
        await _bookingService.HoldSeatsAsync(
            request.ShowtimeId,
            new HoldSeatsRequest(request.ShowtimeSeatIds),
            staffUserId,
            strategyOverride: null,
            cancellationToken: ct);

        // 2. Create booking through existing IBookingService
        var booking = await _bookingService.CreateBookingAsync(
            new CreateBookingRequest(request.ShowtimeId, request.ShowtimeSeatIds, request.VoucherCode),
            staffUserId,
            cancellationToken: ct);

        // 3. Complete counter payment immediately (synchronous QR ticket generation for instant printing)
        return await _bookingService.CompleteMockPaymentAsync(
            new CompleteMockPaymentRequest(booking.Id, Succeed: true, PaymentMethod: method),
            staffUserId,
            processSynchronously: true,
            cancellationToken: ct);
    }
}
