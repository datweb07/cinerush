using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CineRush.Infrastructure.Messaging;

/// <summary>
/// Idempotent post-payment processor:
/// 1. Deduplicates redelivered messages via 'processed_messages' PK.
/// 2. Generates PNG QR code for every ticket and uploads via IImageStorageService (Cloudinary / fallback).
/// 3. Sends booking confirmation email via HTTP API (Resend / Brevo / LogOnly).
/// 4. Pushes realtime SignalR 'TicketsReady' notification to the customer.
/// </summary>
public sealed class BookingPostConfirmationProcessor : IBookingPostConfirmationProcessor
{
    private readonly CineRushDbContext _db;
    private readonly IQrCodeGenerator _qrGenerator;
    private readonly IImageStorageService _imageStorage;
    private readonly IEmailService _emailService;
    private readonly IRealtimeSeatNotifier _realtimeNotifier;
    private readonly INotificationService _notificationService;
    private readonly IDateTimeProvider _clock;
    private readonly IQueueMetricsTracker _queueMetrics;
    private readonly ILogger<BookingPostConfirmationProcessor> _logger;

    public BookingPostConfirmationProcessor(
        CineRushDbContext db,
        IQrCodeGenerator qrGenerator,
        IImageStorageService imageStorage,
        IEmailService emailService,
        IRealtimeSeatNotifier realtimeNotifier,
        INotificationService notificationService,
        IDateTimeProvider clock,
        IQueueMetricsTracker queueMetrics,
        ILogger<BookingPostConfirmationProcessor> logger)
    {
        _db = db;
        _qrGenerator = qrGenerator;
        _imageStorage = imageStorage;
        _emailService = emailService;
        _realtimeNotifier = realtimeNotifier;
        _notificationService = notificationService;
        _clock = clock;
        _queueMetrics = queueMetrics;
        _logger = logger;
    }

    public async Task<bool> ProcessAsync(BookingConfirmedMessage message, CancellationToken cancellationToken = default)
    {
        if (message.SimulateFailure)
        {
            throw new InvalidOperationException($"Simulated consumer failure for MessageId={message.MessageId}");
        }

        // Fast idempotency check
        var alreadyProcessed = await _db.ProcessedMessages
            .AsNoTracking()
            .AnyAsync(p => p.MessageId == message.MessageId, cancellationToken);

        if (alreadyProcessed)
        {
            _queueMetrics.RecordDuplicateSkipped();
            _logger.LogInformation("Skipping duplicate BookingConfirmed message {MessageId}", message.MessageId);
            return false;
        }

        var booking = await _db.Bookings
            .Include(b => b.Showtime).ThenInclude(s => s.Movie)
            .Include(b => b.Showtime).ThenInclude(s => s.Auditorium).ThenInclude(a => a.Cinema)
            .Include(b => b.Tickets).ThenInclude(t => t.ShowtimeSeat).ThenInclude(ss => ss.Seat)
            .FirstOrDefaultAsync(b => b.Id == message.BookingId, cancellationToken);

        if (booking is null)
        {
            _logger.LogWarning("Booking {BookingId} not found while processing message {MessageId}", message.BookingId, message.MessageId);
            return false;
        }

        var now = _clock.UtcNow;

        // 1. Generate QR PNGs and upload to Cloudinary (or inline fallback) for each ticket
        foreach (var ticket in booking.Tickets)
        {
            if (!string.IsNullOrWhiteSpace(ticket.QrImageUrl))
                continue;

            var qrPayload = $"CINERUSH|{ticket.TicketCode}|{ticket.QrPayloadHash}";
            var pngBytes = _qrGenerator.GeneratePng(qrPayload, pixelsPerModule: 8);

            await using var stream = new MemoryStream(pngBytes);
            var upload = await _imageStorage.UploadImageAsync(
                stream,
                $"{ticket.TicketCode}.png",
                "qr-tickets",
                cancellationToken);

            ticket.AttachQrImage(upload.Url, upload.PublicId, now);
        }

        // 2. Record MessageId in processed_messages atomically with QR updates
        _db.ProcessedMessages.Add(new ProcessedMessage(
            message.MessageId,
            nameof(BookingPostConfirmationProcessor),
            now));

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Concurrent redelivery already persisted this message
            _queueMetrics.RecordDuplicateSkipped();
            return false;
        }

        // 3. Send email confirmation via HTTP API (Resend/Brevo/LogOnly)
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == booking.UserId, cancellationToken);
        if (user is not null && !string.IsNullOrWhiteSpace(user.Email))
        {
            var seatCodes = booking.Tickets
                .Select(t => t.ShowtimeSeat?.Seat?.SeatCode ?? string.Empty)
                .Where(c => !string.IsNullOrEmpty(c))
                .OrderBy(c => c)
                .ToArray();

            var ticketCodes = booking.Tickets.Select(t => t.TicketCode).ToArray();

            await _emailService.SendBookingConfirmationAsync(
                new BookingConfirmationEmail(
                    user.Email,
                    user.FullName,
                    booking.BookingCode,
                    booking.Showtime.Movie.Title,
                    booking.Showtime.Auditorium.Cinema.Name,
                    booking.Showtime.Auditorium.Name,
                    booking.Showtime.StartsAt,
                    booking.TotalAmount,
                    seatCodes,
                    ticketCodes),
                cancellationToken);
        }

        // 4. Push realtime SignalR notification that QR e-tickets are ready
        try
        {
            await _notificationService.CreateAsync(
                booking.UserId,
                "TicketsReady",
                "Vé điện tử QR đã sẵn sàng",
                $"Mã QR cho phim {booking.Showtime.Movie.Title} ({booking.BookingCode}) đã sẵn sàng sử dụng.",
                $"/Bookings/Confirmation/{booking.Id}",
                cancellationToken);

            await _realtimeNotifier.NotifyUserBookingAsync(
                booking.UserId,
                new BookingRealtimeNotification(
                    booking.Id,
                    booking.BookingCode,
                    "TicketsReady",
                    $"Your QR e-tickets for {booking.Showtime.Movie.Title} ({booking.BookingCode}) are ready!",
                    _clock.UtcNow),
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SignalR TicketsReady push failed for BookingId={BookingId}", booking.Id);
        }

        _logger.LogInformation(
            "Processed BookingConfirmed message {MessageId} for Booking {BookingCode}: generated {TicketCount} QR ticket(s).",
            message.MessageId, booking.BookingCode, booking.Tickets.Count);

        return true;
    }
}
