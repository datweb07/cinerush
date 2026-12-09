namespace CineRush.Application.Account;

public sealed record NotificationPreferenceDto(
    bool EmailShowtimeReminders,
    bool EmailPromotions,
    bool EmailNewReleases,
    bool InAppShowtimeReminders,
    bool InAppPromotions,
    DateTimeOffset? MarketingConsentAt,
    DateTimeOffset? CookieConsentAt,
    string UnsubscribeToken);

public sealed record UpdateNotificationPreferenceRequest(
    bool EmailShowtimeReminders,
    bool EmailPromotions,
    bool EmailNewReleases,
    bool InAppShowtimeReminders,
    bool InAppPromotions,
    bool? CookieConsentGranted = null);

public sealed record PersonalDataExportDto(
    DateTimeOffset ExportedAtUtc,
    string LegalBasis,
    object Profile,
    NotificationPreferenceDto NotificationPreferences,
    IReadOnlyCollection<object> Bookings,
    IReadOnlyCollection<object> WalletLedger,
    IReadOnlyCollection<object> LoyaltyTransactions,
    IReadOnlyCollection<object> SupportTickets);

public sealed record CreateSupportTicketRequest(
    string FullName,
    string Email,
    string? PhoneNumber,
    string Subject,
    string Message);

public sealed record SupportTicketDto(
    Guid Id,
    string TicketCode,
    string FullName,
    string Email,
    string Subject,
    string Message,
    string Status,
    string? AdminReply,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RepliedAt);

public interface IAccountPrivacyAndSupportService
{
    Task<NotificationPreferenceDto> GetNotificationPreferencesAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<NotificationPreferenceDto> UpdateNotificationPreferencesAsync(Guid userId, UpdateNotificationPreferenceRequest request, CancellationToken cancellationToken = default);
    Task<bool> UnsubscribeByTokenAsync(string token, CancellationToken cancellationToken = default);

    Task<PersonalDataExportDto> ExportPersonalDataAsync(Guid userId, CancellationToken cancellationToken = default);
    Task AnonymizeAccountAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<SupportTicketDto> CreateSupportTicketAsync(CreateSupportTicketRequest request, Guid? userId, CancellationToken cancellationToken = default);
    Task<SupportTicketDto> LookupSupportTicketAsync(string ticketCode, string email, CancellationToken cancellationToken = default);
    Task<IReadOnlyCollection<SupportTicketDto>> GetMySupportTicketsAsync(Guid userId, CancellationToken cancellationToken = default);
}
