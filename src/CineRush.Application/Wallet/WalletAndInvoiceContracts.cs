namespace CineRush.Application.Wallet;

public sealed record WalletLedgerItemDto(
    Guid Id,
    string EntryType,
    decimal AmountDelta,
    decimal BalanceAfter,
    string Description,
    Guid? ReferenceId,
    DateTimeOffset CreatedAt);

public sealed record WalletSummaryDto(
    Guid WalletAccountId,
    decimal Balance,
    string Currency,
    IReadOnlyCollection<WalletLedgerItemDto> RecentEntries);

public sealed record WalletTopUpRequest(
    decimal Amount,
    string? Description = null);

public sealed record GiftCardDto(
    Guid Id,
    string Code,
    decimal InitialBalance,
    decimal RemainingBalance,
    string? RecipientEmail,
    string? RecipientName,
    string? Message,
    DateTimeOffset ExpiresAt,
    bool IsActive);

public sealed record PurchaseGiftCardRequest(
    decimal Amount,
    string? RecipientEmail = null,
    string? RecipientName = null,
    string? Message = null);

public sealed record RedeemGiftCardRequest(string Code);

public sealed record CreateInvoiceRequestDto(
    Guid BookingId,
    string TaxCode,
    string CompanyName,
    string CompanyAddress,
    string RecipientEmail);

public sealed record InvoiceDto(
    Guid Id,
    Guid BookingId,
    string InvoiceNumber,
    string TaxCode,
    string CompanyName,
    string CompanyAddress,
    string RecipientEmail,
    decimal TotalAmount,
    string Status,
    DateTimeOffset CreatedAt);

public interface IWalletService
{
    Task<WalletSummaryDto> GetMyWalletAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<WalletSummaryDto> CreditAsync(
        Guid userId,
        decimal amount,
        string entryType,
        string description,
        string idempotencyKey,
        Guid? referenceId = null,
        CancellationToken cancellationToken = default);

    Task<WalletSummaryDto> DebitAsync(
        Guid userId,
        decimal amount,
        string entryType,
        string description,
        string idempotencyKey,
        Guid? referenceId = null,
        CancellationToken cancellationToken = default);
}

public interface IGiftCardService
{
    Task<GiftCardDto> PurchaseAsync(Guid purchaserUserId, PurchaseGiftCardRequest request, CancellationToken cancellationToken = default);
    Task<GiftCardDto> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<WalletSummaryDto> RedeemToWalletAsync(Guid userId, string code, CancellationToken cancellationToken = default);
}

public interface IInvoiceService
{
    Task<InvoiceDto> RequestVatInvoiceAsync(Guid userId, CreateInvoiceRequestDto request, CancellationToken cancellationToken = default);
    Task<InvoiceDto?> GetByBookingIdAsync(Guid bookingId, Guid userId, bool isStaffOrAdmin, CancellationToken cancellationToken = default);
    Task<(byte[] PdfBytes, string FileName)> GenerateReceiptPdfAsync(Guid bookingId, Guid userId, bool isStaffOrAdmin, CancellationToken cancellationToken = default);
}

public interface IBirthdayRewardService
{
    Task<int> ProcessMonthlyBirthdayRewardsAsync(CancellationToken cancellationToken = default);
}
