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

public sealed record FoodItemDto(
    Guid Id,
    string Name,
    string Description,
    string Category,
    decimal Price,
    string? ImageUrl);

public sealed record BookingFoodItemRequest(
    Guid FoodItemId,
    int Quantity);

public sealed record BookingFoodItemDto(
    Guid FoodItemId,
    string Name,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    string? PickupCode = null);

public sealed record PaymentStatusDto(
    Guid BookingId,
    string BookingCode,
    string BookingStatus,
    string PaymentStatus,
    string PaymentMethod,
    bool CanRetry,
    int HoldRemainingSeconds);

public sealed record SuggestVouchersRequest(
    Guid ShowtimeId,
    decimal SubtotalAmount,
    string? TicketCategoryCode = null);

public sealed record VoucherSuggestionItemDto(
    string Code,
    string DiscountType,
    decimal DiscountValue,
    bool IsEligible,
    decimal DiscountAmount,
    string? IneligibleReason);

public sealed record SuggestVouchersResponse(
    string? BestVoucherCode,
    decimal BestDiscountAmount,
    IReadOnlyCollection<VoucherSuggestionItemDto> Suggestions);

public sealed record CreateBookingRequest(
    Guid ShowtimeId,
    IReadOnlyCollection<Guid> ShowtimeSeatIds,
    string? VoucherCode,
    IReadOnlyCollection<BookingFoodItemRequest>? FoodItems = null,
    string? TicketCategoryCode = null);

public sealed record TicketCategoryDto(
    Guid Id,
    string Code,
    string Name,
    string Description,
    string DiscountType,
    decimal DiscountValue,
    bool OnlineEnabled,
    bool PosEnabled,
    bool RequiresIdCheck,
    int? MinAge,
    int? MaxAge);

public sealed record CancellationPolicyTierDto(
    Guid Id,
    string Name,
    double MinHoursBeforeShowtime,
    decimal RefundPercentage,
    bool AllowCancellation,
    string Description);

public sealed record ExtendHoldResponse(
    Guid ShowtimeId,
    IReadOnlyCollection<Guid> ShowtimeSeatIds,
    DateTimeOffset NewHoldExpiresAt,
    int ExtendedMinutes);

public sealed record ShowtimeOverlapWarningDto(
    bool HasOverlap,
    string? ConflictingMovieTitle,
    DateTimeOffset? ConflictingStartsAt,
    string? ConflictingBookingCode,
    string? Message);

public sealed record PreviewVoucherRequest(
    string VoucherCode,
    decimal SubtotalAmount);

public sealed record PreviewVoucherResponse(
    string VoucherCode,
    decimal SubtotalAmount,
    decimal DiscountAmount,
    decimal FinalAmount);

public sealed record CompleteMockPaymentRequest(
    Guid BookingId,
    bool Succeed = true,
    string? PaymentMethod = null);

public sealed record CheckoutPaymentRequest(
    Guid BookingId,
    string PaymentMethod = "VietQR");

public sealed record CheckoutPaymentResponse(
    Guid BookingId,
    string BookingCode,
    string PaymentMethod,
    bool RequiresRedirect,
    string? RedirectUrl,
    BookingDetailDto? Booking);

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
    DateTimeOffset? RefundedAt,
    string PaymentMethod = "VietQR");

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
    IReadOnlyCollection<BookingTicketDto> Tickets,
    IReadOnlyCollection<BookingFoodItemDto>? FoodItems = null,
    string? PriceBreakdownJson = null,
    decimal? RefundAmount = null,
    string? CancellationReason = null);
