using CineRush.Domain.Enums;

namespace CineRush.Application.Loyalty;

public sealed record MembershipTierDto(
    Guid Id,
    string Code,
    string Name,
    int MinPoints,
    decimal EarnMultiplier,
    decimal DiscountPercent,
    string BadgeColor);

public sealed record LoyaltyTransactionDto(
    Guid Id,
    string Type,
    int PointsDelta,
    int BalanceAfter,
    string Description,
    Guid? BookingId,
    DateTimeOffset CreatedAt);

public sealed record LoyaltySummaryDto(
    int CurrentPoints,
    int LifetimePoints,
    MembershipTierDto CurrentTier,
    MembershipTierDto? NextTier,
    int PointsToNextTier,
    int ProgressPercent,
    IReadOnlyCollection<MembershipTierDto> AllTiers,
    IReadOnlyCollection<LoyaltyTransactionDto> RecentTransactions);

public sealed record UserVoucherDto(
    Guid UserVoucherId,
    Guid VoucherId,
    string Code,
    DiscountType DiscountType,
    decimal DiscountValue,
    decimal MinOrderAmount,
    decimal? MaxDiscountAmount,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidTo,
    bool IsActive,
    bool IsRedeemed,
    bool IsExpired,
    DateTimeOffset ClaimedAt,
    DateTimeOffset? RedeemedAt);

public sealed record RedeemPointsRequest(int PointsCost);

public sealed record RedeemPointsResponse(
    int PointsSpent,
    int RemainingPoints,
    UserVoucherDto Voucher);

public sealed record ClaimVoucherRequest(string Code);

public interface ILoyaltyService
{
    Task<LoyaltySummaryDto> GetSummaryAsync(Guid userId, CancellationToken cancellationToken = default);

    Task AwardBookingPointsAsync(
        Guid userId,
        Guid bookingId,
        decimal paidAmount,
        string bookingCode,
        CancellationToken cancellationToken = default);

    Task<RedeemPointsResponse> RedeemPointsForVoucherAsync(
        Guid userId,
        int pointsCost,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<UserVoucherDto>> GetUserVoucherWalletAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<UserVoucherDto> ClaimVoucherAsync(
        Guid userId,
        string voucherCode,
        CancellationToken cancellationToken = default);

    Task MarkUserVoucherRedeemedIfOwnedAsync(
        Guid userId,
        Guid voucherId,
        Guid bookingId,
        CancellationToken cancellationToken = default);
}
