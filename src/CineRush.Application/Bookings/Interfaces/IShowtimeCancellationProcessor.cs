namespace CineRush.Application.Bookings.Interfaces;

public sealed record ShowtimeCancelledMessage(
    Guid MessageId,
    Guid ShowtimeId,
    string Reason,
    DateTimeOffset? RescheduledStartsAt,
    Guid? AdminUserId,
    DateTimeOffset OccurredAtUtc);

public sealed record ShowtimeCancellationResult(
    Guid ShowtimeId,
    int CancelledBookingsCount,
    decimal TotalRefundedAmount,
    int NotifiedUsersCount,
    bool AlreadyProcessed);

public interface IShowtimeCancellationProcessor
{
    Task<ShowtimeCancellationResult> ProcessAsync(
        ShowtimeCancelledMessage message,
        CancellationToken cancellationToken = default);
}

public interface IShowtimeCancelledPublisher
{
    Task PublishShowtimeCancelledAsync(
        ShowtimeCancelledMessage message,
        CancellationToken cancellationToken = default);
}
