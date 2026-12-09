using System.Security.Cryptography;
using CineRush.Application.Account;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Common;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Infrastructure.Privacy;

public sealed class AccountPrivacyAndSupportService : IAccountPrivacyAndSupportService
{
    private readonly CineRushDbContext _db;
    private readonly IDateTimeProvider _clock;

    public AccountPrivacyAndSupportService(CineRushDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<NotificationPreferenceDto> GetNotificationPreferencesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var pref = await EnsurePreferenceAsync(userId, cancellationToken);
        return MapPref(pref);
    }

    public async Task<NotificationPreferenceDto> UpdateNotificationPreferencesAsync(
        Guid userId,
        UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken = default)
    {
        var pref = await EnsurePreferenceAsync(userId, cancellationToken);
        pref.UpdatePreferences(
            request.EmailShowtimeReminders,
            request.EmailPromotions,
            request.EmailNewReleases,
            request.InAppShowtimeReminders,
            request.InAppPromotions,
            request.CookieConsentGranted,
            _clock.UtcNow);

        await _db.SaveChangesAsync(cancellationToken);
        return MapPref(pref);
    }

    public async Task<bool> UnsubscribeByTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var normalized = token.Trim();
        var pref = await _db.NotificationPreferences
            .FirstOrDefaultAsync(p => p.UnsubscribeToken == normalized, cancellationToken);

        if (pref is null)
            return false;

        pref.UnsubscribeMarketingEmails(_clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<PersonalDataExportDto> ExportPersonalDataAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new DomainException("USER_NOT_FOUND", "Không tìm thấy tài khoản.");

        var pref = await GetNotificationPreferencesAsync(userId, cancellationToken);

        var bookings = await _db.Bookings
            .AsNoTracking()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => (object)new
            {
                b.BookingCode,
                Status = b.Status.ToString(),
                b.SubtotalAmount,
                b.DiscountAmount,
                b.TotalAmount,
                b.CreatedAt,
                b.ConfirmedAt,
                b.CancelledAt
            })
            .ToListAsync(cancellationToken);

        var walletLedger = await _db.WalletLedgerEntries
            .AsNoTracking()
            .Where(w => w.UserId == userId)
            .OrderByDescending(w => w.CreatedAt)
            .Select(w => (object)new
            {
                w.EntryType,
                w.AmountDelta,
                w.BalanceAfter,
                w.Description,
                w.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var loyalty = await _db.LoyaltyTransactions
            .AsNoTracking()
            .Where(l => l.UserId == userId)
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => (object)new
            {
                l.Type,
                l.PointsDelta,
                l.BalanceAfter,
                l.Description,
                l.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var tickets = await _db.ContactMessages
            .AsNoTracking()
            .Where(c => c.UserId == userId || c.Email == (user.Email ?? string.Empty).ToLower())
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => (object)new
            {
                c.TicketCode,
                c.Subject,
                c.Status,
                c.CreatedAt,
                c.RepliedAt
            })
            .ToListAsync(cancellationToken);

        return new PersonalDataExportDto(
            _clock.UtcNow,
            "Nghị định 13/2023/NĐ-CP về bảo vệ dữ liệu cá nhân",
            new
            {
                user.Id,
                user.FullName,
                user.Email,
                user.PhoneNumber,
                user.DateOfBirth,
                user.LoyaltyPoints,
                user.LifetimeLoyaltyPoints,
                user.CreatedAt
            },
            pref,
            bookings,
            walletLedger,
            loyalty,
            tickets);
    }

    public async Task AnonymizeAccountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new DomainException("USER_NOT_FOUND", "Không tìm thấy tài khoản.");

        // Anonymize PII while retaining Bookings/Payments/Tickets/WalletLedger for statutory accounting compliance
        var anonEmail = $"deleted-{user.Id:N}@anonymized.local";
        user.FullName = "Người dùng đã ẩn danh";
        user.Email = anonEmail;
        user.NormalizedEmail = anonEmail.ToUpperInvariant();
        user.UserName = anonEmail;
        user.NormalizedUserName = anonEmail.ToUpperInvariant();
        user.PhoneNumber = null;
        user.DateOfBirth = null;
        user.AvatarUrl = null;
        user.AvatarPublicId = null;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        user.SecurityStamp = Guid.NewGuid().ToString("N");

        var pref = await _db.NotificationPreferences.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        pref?.UnsubscribeMarketingEmails(now);

        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in activeTokens)
        {
            token.Revoke(now);
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<SupportTicketDto> CreateSupportTicketAsync(
        CreateSupportTicketRequest request,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var ticketCode = $"CS-{now:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2))}";
        var entity = new ContactMessage(
            request.FullName,
            request.Email,
            request.PhoneNumber,
            request.Subject,
            request.Message,
            ticketCode,
            userId);

        _db.ContactMessages.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return MapTicket(entity);
    }

    public async Task<SupportTicketDto> LookupSupportTicketAsync(
        string ticketCode,
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = (ticketCode ?? string.Empty).Trim().ToUpperInvariant();
        var normalizedEmail = (email ?? string.Empty).Trim().ToLowerInvariant();

        var ticket = await _db.ContactMessages
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TicketCode == normalizedCode && c.Email == normalizedEmail, cancellationToken)
            ?? throw new DomainException("SUPPORT_TICKET_NOT_FOUND", "Không tìm thấy yêu cầu hỗ trợ khớp với mã yêu cầu và email đã nhập.");

        return MapTicket(ticket);
    }

    public async Task<IReadOnlyCollection<SupportTicketDto>> GetMySupportTicketsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var userEmail = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(cancellationToken);
        var normalizedEmail = (userEmail ?? string.Empty).ToLowerInvariant();

        var items = await _db.ContactMessages
            .AsNoTracking()
            .Where(c => c.UserId == userId || (!string.IsNullOrEmpty(normalizedEmail) && c.Email == normalizedEmail))
            .OrderByDescending(c => c.CreatedAt)
            .Take(30)
            .ToListAsync(cancellationToken);

        return items.Select(MapTicket).ToArray();
    }

    private async Task<NotificationPreference> EnsurePreferenceAsync(Guid userId, CancellationToken cancellationToken)
    {
        var existing = await _db.NotificationPreferences
            .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (existing is not null)
            return existing;

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var created = new NotificationPreference(userId, token);
        _db.NotificationPreferences.Add(created);
        await _db.SaveChangesAsync(cancellationToken);
        return created;
    }

    private static NotificationPreferenceDto MapPref(NotificationPreference p) => new(
        p.EmailShowtimeReminders,
        p.EmailPromotions,
        p.EmailNewReleases,
        p.InAppShowtimeReminders,
        p.InAppPromotions,
        p.MarketingConsentAt,
        p.CookieConsentAt,
        p.UnsubscribeToken);

    private static SupportTicketDto MapTicket(ContactMessage c) => new(
        c.Id,
        c.TicketCode ?? $"CS-{c.Id.ToString("N")[..6].ToUpperInvariant()}",
        c.FullName,
        c.Email,
        c.Subject,
        c.Message,
        c.Status,
        c.AdminReply,
        c.CreatedAt,
        c.RepliedAt);
}
