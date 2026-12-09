using System.Data;
using System.Security.Cryptography;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Notifications;
using CineRush.Application.Wallet;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CineRush.Infrastructure.Wallet;

public sealed class WalletService : IWalletService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;

    public WalletService(CineRushDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<WalletSummaryDto> GetMyWalletAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var wallet = await EnsureWalletExistsAsync(userId, cancellationToken);
        return await LoadSummaryAsync(wallet.Id, userId, cancellationToken);
    }

    public Task<WalletSummaryDto> CreditAsync(
        Guid userId,
        decimal amount,
        string entryType,
        string description,
        string idempotencyKey,
        Guid? referenceId = null,
        CancellationToken cancellationToken = default)
        => MutateBalanceAsync(userId, amount, isDebit: false, entryType, description, idempotencyKey, referenceId, cancellationToken);

    public Task<WalletSummaryDto> DebitAsync(
        Guid userId,
        decimal amount,
        string entryType,
        string description,
        string idempotencyKey,
        Guid? referenceId = null,
        CancellationToken cancellationToken = default)
        => MutateBalanceAsync(userId, amount, isDebit: true, entryType, description, idempotencyKey, referenceId, cancellationToken);

    private async Task<WalletSummaryDto> MutateBalanceAsync(
        Guid userId,
        decimal amount,
        bool isDebit,
        string entryType,
        string description,
        string idempotencyKey,
        Guid? referenceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new DomainException("WALLET_IDEMPOTENCY_REQUIRED", "Thiếu khóa chống trùng giao dịch ví.");

        var normalizedKey = idempotencyKey.Trim();

        // Ensure account row exists before taking row-level lock
        var ensured = await EnsureWalletExistsAsync(userId, cancellationToken);

        var executionStrategy = _db.Database.CreateExecutionStrategy();
        var walletId = await executionStrategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var now = _clock.UtcNow;

            // Row-level pessimistic lock on wallet_accounts prevents concurrent double-spend
            var wallet = await _db.WalletAccounts
                .FromSqlRaw("SELECT * FROM wallet_accounts WHERE user_id = {0} FOR UPDATE", userId)
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new DomainException("WALLET_NOT_FOUND", "Không tìm thấy Ví CineRush.");

            // Idempotent replay check inside the locked transaction
            var existingEntry = await _db.WalletLedgerEntries
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.IdempotencyKey == normalizedKey, cancellationToken);

            if (existingEntry is not null)
            {
                await tx.CommitAsync(cancellationToken);
                return wallet.Id;
            }

            var entry = isDebit
                ? wallet.Debit(amount, entryType, description, normalizedKey, referenceId, now)
                : wallet.Credit(amount, entryType, description, normalizedKey, referenceId, now);

            _db.WalletLedgerEntries.Add(entry);
            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return wallet.Id;
        });

        return await LoadSummaryAsync(walletId != Guid.Empty ? walletId : ensured.Id, userId, cancellationToken);
    }

    private async Task<WalletAccount> EnsureWalletExistsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var existing = await _db.WalletAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken);
        if (existing is not null)
            return existing;

        var created = new WalletAccount(userId, 0m);
        _db.WalletAccounts.Add(created);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _db.Entry(created).State = EntityState.Detached;
            return await _db.WalletAccounts.AsNoTracking().FirstAsync(w => w.UserId == userId, cancellationToken);
        }
    }

    private async Task<WalletSummaryDto> LoadSummaryAsync(Guid walletId, Guid userId, CancellationToken cancellationToken)
    {
        var wallet = await _db.WalletAccounts
            .AsNoTracking()
            .FirstAsync(w => w.Id == walletId, cancellationToken);

        var entries = await _db.WalletLedgerEntries
            .AsNoTracking()
            .Where(e => e.UserId == userId)
            .OrderByDescending(e => e.CreatedAt)
            .Take(30)
            .Select(e => new WalletLedgerItemDto(
                e.Id,
                e.EntryType,
                e.AmountDelta,
                e.BalanceAfter,
                e.Description,
                e.ReferenceId,
                e.CreatedAt))
            .ToListAsync(cancellationToken);

        return new WalletSummaryDto(wallet.Id, wallet.Balance, wallet.Currency, entries);
    }
}

public sealed class GiftCardService : IGiftCardService
{
    private readonly CineRushDbContext _db;
    private readonly IWalletService _walletService;
    private readonly INotificationService _notificationService;
    private readonly IDateTimeProvider _clock;

    public GiftCardService(
        CineRushDbContext db,
        IWalletService walletService,
        INotificationService notificationService,
        IDateTimeProvider clock)
    {
        _db = db;
        _walletService = walletService;
        _notificationService = notificationService;
        _clock = clock;
    }

    public async Task<GiftCardDto> PurchaseAsync(
        Guid purchaserUserId,
        PurchaseGiftCardRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var validityDaysRaw = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "GiftCard.DefaultValidityDays")
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken);
        var validityDays = int.TryParse(validityDaysRaw, out var d) && d > 0 ? d : 365;

        var code = $"GC-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2))}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2))}";
        var card = new GiftCard(
            code,
            request.Amount,
            now.AddDays(validityDays),
            purchaserUserId,
            request.RecipientEmail,
            request.RecipientName,
            request.Message);

        _db.GiftCards.Add(card);
        await _db.SaveChangesAsync(cancellationToken);

        await _notificationService.CreateAsync(
            purchaserUserId,
            "GiftCardPurchased",
            "Mua thẻ quà tặng thành công",
            $"Mã thẻ quà tặng {card.Code} trị giá {card.InitialBalance:N0} đ đã sẵn sàng sử dụng.",
            "/Vouchers",
            cancellationToken);

        return Map(card);
    }

    public async Task<GiftCardDto> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
        var card = await _db.GiftCards
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Code == normalized, cancellationToken)
            ?? throw new DomainException("GIFTCARD_NOT_FOUND", $"Không tìm thấy thẻ quà tặng '{normalized}'.");

        return Map(card);
    }

    public async Task<WalletSummaryDto> RedeemToWalletAsync(
        Guid userId,
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
        var executionStrategy = _db.Database.CreateExecutionStrategy();

        var (cardId, redeemedAmount) = await executionStrategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var now = _clock.UtcNow;

            var card = await _db.GiftCards
                .FromSqlRaw("SELECT * FROM gift_cards WHERE code = {0} FOR UPDATE", normalized)
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new DomainException("GIFTCARD_NOT_FOUND", $"Không tìm thấy thẻ quà tặng '{normalized}'.");

            var amount = card.RedeemFullToWallet(userId, now);
            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return (card.Id, amount);
        });

        return await _walletService.CreditAsync(
            userId,
            redeemedAmount,
            "GiftCardRedeem",
            $"Nạp thẻ quà tặng {normalized} vào Ví CineRush",
            $"giftcard-redeem:{normalized}",
            cardId,
            cancellationToken);
    }

    private static GiftCardDto Map(GiftCard g) => new(
        g.Id,
        g.Code,
        g.InitialBalance,
        g.RemainingBalance,
        g.RecipientEmail,
        g.RecipientName,
        g.Message,
        g.ExpiresAt,
        g.IsActive);
}
