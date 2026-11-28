using CineRush.Domain.Enums;

namespace CineRush.Application.Bookings.DTOs;

public enum SeatLockStrategy
{
    OptimisticConcurrency = 0,
    PessimisticLock = 1,
    UniqueConstraint = 2,
    RedisDistributedLock = 3
}

public sealed record ShowtimeSeatDto(
    Guid ShowtimeSeatId,
    Guid SeatId,
    string RowLabel,
    int ColNumber,
    string SeatCode,
    SeatType SeatType,
    ShowtimeSeatStatus EffectiveStatus,
    decimal Price,
    bool IsHeldByCurrentUser,
    DateTimeOffset? HoldExpiresAt);

public sealed record ShowtimeSeatMapDto(
    Guid ShowtimeId,
    Guid MovieId,
    string MovieTitle,
    string CinemaName,
    string AuditoriumName,
    int TotalRows,
    int TotalCols,
    DateTimeOffset StartsAt,
    DateTimeOffset ServerUtcNow,
    IReadOnlyCollection<ShowtimeSeatDto> Seats);

public sealed record HoldSeatsRequest(
    IReadOnlyCollection<Guid> ShowtimeSeatIds);

public sealed record HoldSeatsResponse(
    Guid ShowtimeId,
    IReadOnlyCollection<Guid> ShowtimeSeatIds,
    DateTimeOffset HoldExpiresAt,
    decimal SubtotalAmount,
    string StrategyUsed);

public sealed record ReleaseSeatsRequest(
    IReadOnlyCollection<Guid> ShowtimeSeatIds);

public sealed record CreateBookingRequest(
    Guid ShowtimeId,
    IReadOnlyCollection<Guid> ShowtimeSeatIds,
    string? VoucherCode);

public sealed record CompleteMockPaymentRequest(
    Guid BookingId,
    bool Succeed = true);

public sealed record MockPaymentWebhookRequest(
    string ProviderTxId,
    string Status,
    decimal Amount,
    DateTimeOffset Timestamp);

public sealed record BookingTicketDto(
    Guid TicketId,
    string TicketCode,
    string SeatCode,
    TicketStatus Status,
    string? QrImageUrl);

public sealed record BookingPaymentDto(
    Guid PaymentId,
    string Provider,
    string ProviderTxId,
    PaymentStatus Status,
    decimal Amount,
    DateTimeOffset? PaidAt,
    DateTimeOffset? RefundedAt);

public sealed record BookingDetailDto(
    Guid Id,
    string BookingCode,
    Guid ShowtimeId,
    string MovieTitle,
    string CinemaName,
    string AuditoriumName,
    DateTimeOffset ShowtimeStartsAt,
    BookingStatus Status,
    decimal SubtotalAmount,
    decimal DiscountAmount,
    decimal TotalAmount,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? CancelledAt,
    IReadOnlyCollection<string> SeatCodes,
    BookingPaymentDto? LatestPayment,
    IReadOnlyCollection<BookingTicketDto> Tickets);
