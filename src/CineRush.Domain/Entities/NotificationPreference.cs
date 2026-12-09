using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class NotificationPreference : BaseEntity
{
    public Guid UserId { get; private set; }
    public bool EmailShowtimeReminders { get; private set; } = true;
    public bool EmailPromotions { get; private set; }
    public bool EmailNewReleases { get; private set; }
    public bool InAppShowtimeReminders { get; private set; } = true;
    public bool InAppPromotions { get; private set; } = true;
    public DateTimeOffset? MarketingConsentAt { get; private set; }
    public DateTimeOffset? CookieConsentAt { get; private set; }
    public string UnsubscribeToken { get; private set; } = string.Empty;

    private NotificationPreference() { }

    public NotificationPreference(Guid userId, string unsubscribeToken)
    {
        if (userId == Guid.Empty)
            throw new DomainException("NOTIFICATION_PREF_USER_REQUIRED", "Tài khoản người dùng không hợp lệ.");
        if (string.IsNullOrWhiteSpace(unsubscribeToken))
            throw new DomainException("NOTIFICATION_PREF_TOKEN_REQUIRED", "Mã hủy đăng ký không hợp lệ.");

        UserId = userId;
        UnsubscribeToken = unsubscribeToken.Trim();
    }

    public void UpdatePreferences(
        bool emailShowtimeReminders,
        bool emailPromotions,
        bool emailNewReleases,
        bool inAppShowtimeReminders,
        bool inAppPromotions,
        bool? cookieConsentGranted,
        DateTimeOffset utcNow)
    {
        EmailShowtimeReminders = emailShowtimeReminders;
        EmailPromotions = emailPromotions;
        EmailNewReleases = emailNewReleases;
        InAppShowtimeReminders = inAppShowtimeReminders;
        InAppPromotions = inAppPromotions;

        if (emailPromotions || emailNewReleases)
        {
            MarketingConsentAt ??= utcNow;
        }
        else
        {
            MarketingConsentAt = null;
        }

        if (cookieConsentGranted == true)
        {
            CookieConsentAt ??= utcNow;
        }
        else if (cookieConsentGranted == false)
        {
            CookieConsentAt = null;
        }

        Touch(utcNow);
    }

    public void UnsubscribeMarketingEmails(DateTimeOffset utcNow)
    {
        EmailPromotions = false;
        EmailNewReleases = false;
        MarketingConsentAt = null;
        Touch(utcNow);
    }
}
