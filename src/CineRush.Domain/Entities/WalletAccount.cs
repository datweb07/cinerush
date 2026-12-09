using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class WalletAccount : BaseEntity
{
    public Guid UserId { get; private set; }
    public decimal Balance { get; private set; }
    public string Currency { get; private set; } = "VND";
    public int Version { get; private set; } = 1;

    public ICollection<WalletLedgerEntry> LedgerEntries { get; private set; } = new List<WalletLedgerEntry>();

    private WalletAccount() { }

    public WalletAccount(Guid userId, decimal initialBalance = 0m)
    {
        if (userId == Guid.Empty)
            throw new DomainException("WALLET_USER_REQUIRED", "Tài khoản ví phải gắn với người dùng hợp lệ.");
        if (initialBalance < 0)
            throw new DomainException("WALLET_BALANCE_INVALID", "Số dư ví không được âm.");

        UserId = userId;
        Balance = initialBalance;
        Currency = "VND";
        Version = 1;
    }

    public WalletLedgerEntry Credit(
        decimal amount,
        string entryType,
        string description,
        string idempotencyKey,
        Guid? referenceId,
        DateTimeOffset utcNow)
    {
        if (amount <= 0)
            throw new DomainException("WALLET_AMOUNT_INVALID", "Số tiền nạp/hoàn vào ví phải lớn hơn 0.");

        Balance += amount;
        Version++;
        Touch(utcNow);

        return new WalletLedgerEntry(Id, UserId, entryType, amount, Balance, description, idempotencyKey, referenceId, utcNow);
    }

    public WalletLedgerEntry Debit(
        decimal amount,
        string entryType,
        string description,
        string idempotencyKey,
        Guid? referenceId,
        DateTimeOffset utcNow)
    {
        if (amount <= 0)
            throw new DomainException("WALLET_AMOUNT_INVALID", "Số tiền thanh toán bằng ví phải lớn hơn 0.");
        if (Balance < amount)
            throw new DomainException("WALLET_INSUFFICIENT_BALANCE", $"Số dư Ví CineRush không đủ (hiện có {Balance:N0} đ, cần {amount:N0} đ).");

        Balance -= amount;
        Version++;
        Touch(utcNow);

        return new WalletLedgerEntry(Id, UserId, entryType, -amount, Balance, description, idempotencyKey, referenceId, utcNow);
    }
}

public class WalletLedgerEntry : BaseEntity
{
    public Guid WalletAccountId { get; private set; }
    public WalletAccount WalletAccount { get; private set; } = null!;

    public Guid UserId { get; private set; }
    public string EntryType { get; private set; } = string.Empty;
    public decimal AmountDelta { get; private set; }
    public decimal BalanceAfter { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public Guid? ReferenceId { get; private set; }

    private WalletLedgerEntry() { }

    public WalletLedgerEntry(
        Guid walletAccountId,
        Guid userId,
        string entryType,
        decimal amountDelta,
        decimal balanceAfter,
        string description,
        string idempotencyKey,
        Guid? referenceId,
        DateTimeOffset utcNow)
    {
        WalletAccountId = walletAccountId;
        UserId = userId;
        EntryType = entryType.Trim();
        AmountDelta = amountDelta;
        BalanceAfter = balanceAfter;
        Description = description.Trim();
        IdempotencyKey = idempotencyKey.Trim();
        ReferenceId = referenceId;
        Touch(utcNow);
    }
}
