using CineRush.Application.Bookings.Interfaces;
using Microsoft.Extensions.Logging;

namespace CineRush.Infrastructure.Bookings;

/// <summary>
/// Phase 3 placeholder publisher. Replaced by RabbitMQ + in-process Channel fallback in Phase 6.
/// </summary>
public sealed class LoggingBookingConfirmedPublisher : IBookingConfirmedPublisher
{
    private readonly ILogger<LoggingBookingConfirmedPublisher> _logger;

    public LoggingBookingConfirmedPublisher(ILogger<LoggingBookingConfirmedPublisher> logger)
    {
        _logger = logger;
    }

    public Task PublishBookingConfirmedAsync(Guid bookingId, Guid userId, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "BookingConfirmed event recorded (Phase 3 sync stub) for BookingId={BookingId}, UserId={UserId}",
            bookingId, userId);
        return Task.CompletedTask;
    }
}
