using System.Data;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Loyalty;
using CineRush.Application.Notifications;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Identity;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CineRush.Infrastructure.Loyalty;

public sealed class LoyaltyService : ILoyaltyService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly INotificationService _notificationService;
    private readonly ILogger<LoyaltyService> _logger;

    public LoyaltyService(
        CineRushDbContext db,
        IDateTimeProvider clock,
        INotificationService notificationService,
        ILogger<LoyaltyService> logger)
    {
        _db = db;
        _clock = clock;
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task<LoyaltySummaryDto> GetSummaryAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new DomainException("USER_NOT_FOUND", "Không tìm thấy tài khoản.");

        var tiers = await _db.MembershipTiers.AsNoTracking()
            .OrderBy(t => t.MinPoints)
            .ToListAsync(cancellationToken);

        var twelveMonthsAgo = _clock.UtcNow.AddDays(-365);
        var annualSpendVnd = await _db.Bookings
            .AsNoTracking()
            .Where(b => b.UserId == userId && b.Status == BookingStatus.Confirmed && b.CreatedAt >= twelveMonthsAgo)
            .SumAsync(b => (decimal?)b.TotalAmount, cancellationToken) ?? 0m;

        var tierDtos = tiers.Select(MapTier).ToArray();
        var currentTier = tiers
            .Where(t => user.LifetimeLoyaltyPoints >= t.MinPoints ||
                        (t.MinAnnualSpendVnd > 0 && annualSpendVnd >= t.MinAnnualSpendVnd))
            .OrderByDescending(t => t.SortOrder)
            .ThenByDescending(t => t.MinPoints)
            .FirstOrDefault()
            ?? tiers.FirstOrDefault()
            ?? new MembershipTier("MEMBER", "Thành viên", 0, 1.0m, 0m, "#6c757d", 1);

        var nextTier = tiers
            .Where(t => t.MinPoints > currentTier.MinPoints)
            .OrderBy(t => t.MinPoints)
            .FirstOrDefault();

        var pointsToNext = nextTier is null ? 0 : Math.Max(0, nextTier.MinPoints - user.LifetimeLoyaltyPoints);
        var progressPercent = nextTier is null
            ? 100
            : Math.Clamp(
                (int)Math.Round(
                    (double)(user.LifetimeLoyaltyPoints - currentTier.MinPoints) /
                    Math.Max(1, nextTier.MinPoints - currentTier.MinPoints) * 100),
                0,
                100);

        var recentTx = await _db.LoyaltyTransactions.AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.CreatedAt)
            .Take(20)
            .Select(t => new LoyaltyTransactionDto(
                t.Id,
                t.Type,
                t.PointsDelta,
                t.BalanceAfter,
                t.Description,
                t.BookingId,
                t.CreatedAt))
            .ToListAsync(cancellationToken);

        return new LoyaltySummaryDto(
            user.LoyaltyPoints,
            user.LifetimeLoyaltyPoints,
            MapTier(currentTier),
            nextTier is null ? null : MapTier(nextTier),
            pointsToNext,
            progressPercent,
            tierDtos,
            recentTx);
    }

    public async Task AwardBookingPointsAsync(
        Guid userId,
        Guid bookingId,
        decimal paidAmount,
        string bookingCode,
        CancellationToken cancellationToken = default)
    {
        if (paidAmount <= 0)
            return;

        var idempotencyKey = $"booking-earn:{bookingId:N}";
        var executionStrategy = _db.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

            // Row-level lock on user to prevent concurrent balance race conditions
            var user = await _db.Users
                .FromSqlRaw("SELECT * FROM users WHERE id = {0} FOR UPDATE", userId)
                .FirstOrDefaultAsync(cancellationToken);

            if (user is null)
            {
                await tx.CommitAsync(cancellationToken);
                return;
            }

            var alreadyAwarded = await _db.LoyaltyTransactions.AsNoTracking()
                .AnyAsync(t => t.UserId == userId && t.IdempotencyKey == idempotencyKey, cancellationToken);

            if (alreadyAwarded)
            {
                await tx.CommitAsync(cancellationToken);
                return;
            }

            var tiers = await _db.MembershipTiers.AsNoTracking()
                .OrderBy(t => t.MinPoints)
                .ToListAsync(cancellationToken);

            var currentTier = tiers
                .Where(t => user.LifetimeLoyaltyPoints >= t.MinPoints)
                .OrderByDescending(t => t.MinPoints)
                .FirstOrDefault();

            var multiplier = currentTier?.EarnMultiplier ?? 1.0m;
            var basePoints = (int)Math.Floor(paidAmount / 10_000m);
            var earnedPoints = Math.Max(1, (int)Math.Round(basePoints * multiplier, MidpointRounding.AwayFromZero));

            user.LoyaltyPoints += earnedPoints;
            user.LifetimeLoyaltyPoints += earnedPoints;

            var newTier = tiers
                .Where(t => user.LifetimeLoyaltyPoints >= t.MinPoints)
                .OrderByDescending(t => t.MinPoints)
                .FirstOrDefault();

            if (newTier is not null)
                user.MembershipTierId = newTier.Id;

            _db.LoyaltyTransactions.Add(new LoyaltyTransaction(
                userId,
                "Earn",
                earnedPoints,
                user.LoyaltyPoints,
                $"Tích điểm từ đơn vé {bookingCode} (x{multiplier:0.##})",
                bookingId,
                idempotencyKey));

            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        });
    }

    public async Task<RedeemPointsResponse> RedeemPointsForVoucherAsync(
        Guid userId,
        int pointsCost,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (pointsCost < 50 || pointsCost > 1000 || pointsCost % 50 != 0)
            throw new DomainException("LOYALTY_REDEEM_AMOUNT_INVALID", "Số điểm đổi phải là bội số của 50 (từ 50 đến 1.000 điểm).");

        var normalizedKey = string.IsNullOrWhiteSpace(idempotencyKey)
            ? throw new DomainException("IDEMPOTENCY_KEY_REQUIRED", "Thiếu mã định danh giao dịch (Idempotency-Key).")
            : $"redeem:{idempotencyKey.Trim()}";

        var executionStrategy = _db.Database.CreateExecutionStrategy();

        RedeemPointsResponse response;
        try
        {
            response = await executionStrategy.ExecuteAsync(async () =>
            {
                await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

                // Row-level pessimistic lock on the user row prevents concurrent double-spend
                var user = await _db.Users
                    .FromSqlRaw("SELECT * FROM users WHERE id = {0} FOR UPDATE", userId)
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? throw new DomainException("USER_NOT_FOUND", "Không tìm thấy tài khoản.");

                // Idempotent replay check inside the locked transaction
                var existingTx = await _db.LoyaltyTransactions.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.UserId == userId && t.IdempotencyKey == normalizedKey, cancellationToken);

                if (existingTx is not null)
                {
                    var replayVoucher = await FindVoucherByTxDescriptionAsync(userId, existingTx.Description, cancellationToken);
                    await tx.CommitAsync(cancellationToken);
                    return new RedeemPointsResponse(Math.Abs(existingTx.PointsDelta), user.LoyaltyPoints, replayVoucher);
                }

                if (user.LoyaltyPoints < pointsCost)
                    throw new DomainException("INSUFFICIENT_LOYALTY_POINTS", $"Số dư điểm không đủ (hiện có {user.LoyaltyPoints:N0} điểm, cần {pointsCost:N0} điểm).");

                var now = _clock.UtcNow;
                var discountAmount = pointsCost * 500m; // 50 pts = 25,000đ, 100 pts = 50,000đ
                var voucherCode = $"LOYAL-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

                var voucher = new Voucher(
                    voucherCode,
                    DiscountType.FixedAmount,
                    discountAmount,
                    minOrderAmount: discountAmount,
                    maxDiscountAmount: null,
                    usageLimit: 1,
                    validFrom: now.AddMinutes(-1),
                    validTo: now.AddDays(30),
                    isActive: true);

                var userVoucher = new UserVoucher(userId, voucher.Id, now);

                user.LoyaltyPoints -= pointsCost;

                _db.Vouchers.Add(voucher);
                _db.UserVouchers.Add(userVoucher);
                _db.LoyaltyTransactions.Add(new LoyaltyTransaction(
                    userId,
                    "Redeem",
                    -pointsCost,
                    user.LoyaltyPoints,
                    $"Đổi {pointsCost:N0} điểm lấy mã ưu đãi {voucherCode} ({discountAmount:N0}đ)",
                    bookingId: null,
                    idempotencyKey: normalizedKey));

                await _db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);

                var dto = MapUserVoucher(userVoucher, voucher, now);
                return new RedeemPointsResponse(pointsCost, user.LoyaltyPoints, dto);
            });
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            _logger.LogInformation("Concurrent idempotent loyalty redemption replay detected for UserId={UserId}", userId);
            var existingTx = await _db.LoyaltyTransactions.AsNoTracking()
                .FirstAsync(t => t.UserId == userId && t.IdempotencyKey == normalizedKey, cancellationToken);
            var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, cancellationToken);
            var replayVoucher = await FindVoucherByTxDescriptionAsync(userId, existingTx.Description, cancellationToken);
            return new RedeemPointsResponse(Math.Abs(existingTx.PointsDelta), user.LoyaltyPoints, replayVoucher);
        }

        try
        {
            await _notificationService.CreateAsync(
                userId,
                "LoyaltyRedeemed",
                "Đổi điểm thưởng thành công",
                $"Bạn đã đổi {response.PointsSpent:N0} điểm lấy mã ưu đãi {response.Voucher.Code}.",
                "/Vouchers",
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist loyalty notification for UserId={UserId}", userId);
        }

        return response;
    }

    public async Task<IReadOnlyCollection<UserVoucherDto>> GetUserVoucherWalletAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var items = await _db.UserVouchers.AsNoTracking()
            .Include(uv => uv.Voucher)
            .Where(uv => uv.UserId == userId)
            .OrderByDescending(uv => uv.ClaimedAt)
            .ToListAsync(cancellationToken);

        return items.Select(uv => MapUserVoucher(uv, uv.Voucher, now)).ToArray();
    }

    public async Task<UserVoucherDto> ClaimVoucherAsync(
        Guid userId,
        string voucherCode,
        CancellationToken cancellationToken = default)
    {
        var normalized = voucherCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalized))
            throw new DomainException("VOUCHER_CODE_REQUIRED", "Vui lòng nhập mã ưu đãi.");

        var now = _clock.UtcNow;
        var voucher = await _db.Vouchers.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Code == normalized, cancellationToken)
            ?? throw new DomainException("VOUCHER_NOT_FOUND", $"Mã ưu đãi '{normalized}' không tồn tại.");

        if (!voucher.IsActive || now > voucher.ValidTo)
            throw new DomainException("VOUCHER_EXPIRED", "Mã ưu đãi này đã hết hạn hoặc tạm ngưng.");

        if (voucher.UsageLimit > 0 && voucher.UsedCount >= voucher.UsageLimit)
            throw new DomainException("VOUCHER_LIMIT_REACHED", "Mã ưu đãi đã hết lượt sử dụng.");

        var existing = await _db.UserVouchers.AsNoTracking()
            .FirstOrDefaultAsync(uv => uv.UserId == userId && uv.VoucherId == voucher.Id, cancellationToken);

        if (existing is not null)
            return MapUserVoucher(existing, voucher, now);

        var userVoucher = new UserVoucher(userId, voucher.Id, now);
        _db.UserVouchers.Add(userVoucher);
        await _db.SaveChangesAsync(cancellationToken);

        return MapUserVoucher(userVoucher, voucher, now);
    }

    public async Task MarkUserVoucherRedeemedIfOwnedAsync(
        Guid userId,
        Guid voucherId,
        Guid bookingId,
        CancellationToken cancellationToken = default)
    {
        var userVoucher = await _db.UserVouchers
            .FirstOrDefaultAsync(uv => uv.UserId == userId && uv.VoucherId == voucherId && uv.RedeemedAt == null, cancellationToken);

        if (userVoucher is null)
            return;

        userVoucher.MarkRedeemed(bookingId, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<UserVoucherDto> FindVoucherByTxDescriptionAsync(
        Guid userId,
        string description,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var latest = await _db.UserVouchers.AsNoTracking()
            .Include(uv => uv.Voucher)
            .Where(uv => uv.UserId == userId && description.Contains(uv.Voucher.Code))
            .OrderByDescending(uv => uv.ClaimedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (latest is not null)
            return MapUserVoucher(latest, latest.Voucher, now);

        var fallback = await _db.UserVouchers.AsNoTracking()
            .Include(uv => uv.Voucher)
            .Where(uv => uv.UserId == userId)
            .OrderByDescending(uv => uv.ClaimedAt)
            .FirstAsync(cancellationToken);

        return MapUserVoucher(fallback, fallback.Voucher, now);
    }

    private static MembershipTierDto MapTier(MembershipTier t) => new(
        t.Id,
        t.Code,
        t.Name,
        t.MinPoints,
        t.EarnMultiplier,
        t.DiscountPercent,
        t.BadgeColor);

    private static UserVoucherDto MapUserVoucher(UserVoucher uv, Voucher v, DateTimeOffset now)
    {
        var isExpired = !v.IsActive || now > v.ValidTo || (v.UsageLimit > 0 && v.UsedCount >= v.UsageLimit && !uv.IsRedeemed);
        return new UserVoucherDto(
            uv.Id,
            v.Id,
            v.Code,
            v.DiscountType,
            v.DiscountValue,
            v.MinOrderAmount,
            v.MaxDiscountAmount,
            v.ValidFrom,
            v.ValidTo,
            v.IsActive,
            uv.IsRedeemed,
            isExpired,
            uv.ClaimedAt,
            uv.RedeemedAt);
    }
}
