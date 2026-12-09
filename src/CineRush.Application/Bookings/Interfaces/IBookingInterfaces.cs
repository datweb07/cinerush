using CineRush.Application.Bookings.DTOs;

namespace CineRush.Application.Bookings.Interfaces;

public interface ISeatHoldStrategy
{
    SeatLockStrategy Strategy { get; }

    Task<HoldSeatsResponse> HoldSeatsAsync(
        Guid showtimeId,
        IReadOnlyList<Guid> orderedSeatIds,
        Guid userId,
        CancellationToken cancellationToken = default);
}

public interface IFoodCatalogService
{
    Task<IReadOnlyCollection<FoodItemDto>> GetActiveFoodItemsAsync(CancellationToken cancellationToken = default);
}

public sealed record PaymentGatewayInitRequest(
    Guid BookingId,
    string BookingCode,
    string ProviderTxId,
    decimal Amount,
    string PaymentMethod,
    string ReturnUrl,
    string ClientIp);

public sealed record PaymentGatewayInitResult(
    string GatewayName,
    string PaymentMethod,
    bool RequiresRedirect,
    string? RedirectUrl);

public interface IPaymentGateway
{
    string Name { get; }
    bool IsConfigured { get; }
    bool SupportsMethod(string paymentMethod);

    Task<PaymentGatewayInitResult> InitializePaymentAsync(
        PaymentGatewayInitRequest request,
        CancellationToken cancellationToken = default);

    bool VerifyReturnSignature(IReadOnlyDictionary<string, string> queryParams);
}

public interface IBookingService
{
    Task<ShowtimeSeatMapDto> GetShowtimeSeatMapAsync(
        Guid showtimeId,
        Guid? currentUserId,
        CancellationToken cancellationToken = default);

    Task<HoldSeatsResponse> HoldSeatsAsync(
        Guid showtimeId,
        HoldSeatsRequest request,
        Guid userId,
        SeatLockStrategy? strategyOverride = null,
        CancellationToken cancellationToken = default);

    Task ReleaseSeatsAsync(
        Guid showtimeId,
        ReleaseSeatsRequest request,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<PreviewVoucherResponse> PreviewVoucherAsync(
        PreviewVoucherRequest request,
        CancellationToken cancellationToken = default);

    Task<BookingDetailDto> CreateBookingAsync(
        CreateBookingRequest request,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<BookingDetailDto> CompleteMockPaymentAsync(
        CompleteMockPaymentRequest request,
        Guid userId,
        bool processSynchronously = false,
        CancellationToken cancellationToken = default);

    Task<BookingDetailDto> HandleMockPaymentWebhookAsync(
        MockPaymentWebhookRequest request,
        string signatureHeader,
        bool processSynchronously = false,
        CancellationToken cancellationToken = default);

    Task<BookingDetailDto> CancelBookingAsync(
        Guid bookingId,
        Guid userId,
        bool isAdmin,
        CancellationToken cancellationToken = default);

    Task<BookingDetailDto> GetBookingByIdAsync(
        Guid bookingId,
        Guid userId,
        bool isStaffOrAdmin,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<BookingDetailDto>> GetUserBookingsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task ResendTicketEmailAsync(
        Guid bookingId,
        Guid userId,
        bool isStaffOrAdmin,
        CancellationToken cancellationToken = default);

    Task<ExtendHoldResponse> ExtendHoldOnceAsync(
        Guid showtimeId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<ShowtimeOverlapWarningDto> CheckOverlappingShowtimesAsync(
        Guid showtimeId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<TicketCategoryDto>> GetTicketCategoriesAsync(
        bool onlineOnly = false,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<CancellationPolicyTierDto>> GetCancellationPolicyTiersAsync(
        CancellationToken cancellationToken = default);

    Task<PaymentStatusDto> GetPaymentStatusAsync(
        Guid bookingId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<SuggestVouchersResponse> SuggestBestVouchersAsync(
        SuggestVouchersRequest request,
        Guid userId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Event port invoked after a booking is confirmed. Implemented as a no-op logger in Phase 3
/// and upgraded to RabbitMQ (+ in-process Channel fallback) in Phase 6.
/// </summary>
public interface IBookingConfirmedPublisher
{
    Task PublishBookingConfirmedAsync(Guid bookingId, Guid userId, CancellationToken cancellationToken = default);
}

public interface IPaymentSignatureService
{
    string ComputeSignature(string providerTxId, string status, decimal amount, DateTimeOffset timestamp);
    bool VerifySignature(string providerTxId, string status, decimal amount, DateTimeOffset timestamp, string providedSignature);
}
