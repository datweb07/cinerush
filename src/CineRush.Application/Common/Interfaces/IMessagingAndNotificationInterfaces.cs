namespace CineRush.Application.Common.Interfaces;

public sealed record BookingConfirmationEmail(
    string ToEmail,
    string CustomerName,
    string BookingCode,
    string MovieTitle,
    string CinemaName,
    string AuditoriumName,
    DateTimeOffset ShowtimeStartsAt,
    decimal TotalAmount,
    IReadOnlyCollection<string> SeatCodes,
    IReadOnlyCollection<string> TicketCodes);

/// <summary>
/// Email delivery over HTTP API (Resend / Brevo) because Render Free blocks outbound SMTP ports 25/465/587.
/// </summary>
public interface IEmailService
{
    Task SendBookingConfirmationAsync(BookingConfirmationEmail email, CancellationToken cancellationToken = default);
    Task SendTransactionalEmailAsync(string toEmail, string toName, string subject, string htmlBody, CancellationToken cancellationToken = default);
}

public interface IQrCodeGenerator
{
    byte[] GeneratePng(string payload, int pixelsPerModule = 10);
}

public sealed record BookingConfirmedMessage(
    Guid MessageId,
    Guid BookingId,
    Guid UserId,
    DateTimeOffset OccurredAtUtc,
    bool SimulateFailure = false);

public sealed record QueueMetricsSnapshot(
    string TransportMode,
    bool BrokerConnected,
    long MainQueueDepth,
    long DeadLetterQueueDepth,
    long MessagesPublished,
    long MessagesProcessed,
    long RetriesAttempted,
    long DeadLetteredCount,
    long DuplicateSkippedCount);

public interface IQueueMetricsTracker
{
    void RecordPublished();
    void RecordProcessed();
    void RecordRetry();
    void RecordDeadLettered();
    void RecordDuplicateSkipped();
    void UpdateBrokerState(string mode, bool connected, long mainDepth, long dlqDepth);
    QueueMetricsSnapshot GetSnapshot();
}

public interface IBookingPostConfirmationProcessor
{
    Task<bool> ProcessAsync(BookingConfirmedMessage message, CancellationToken cancellationToken = default);
}
