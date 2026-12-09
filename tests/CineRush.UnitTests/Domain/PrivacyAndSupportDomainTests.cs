using CineRush.Domain.Entities;

namespace CineRush.UnitTests.Domain;

public sealed class PrivacyAndSupportDomainTests
{
    [Fact]
    public void NotificationPreference_UpdateAndUnsubscribe_TracksConsentTimestamps()
    {
        var now = DateTimeOffset.UtcNow;
        var pref = new NotificationPreference(Guid.NewGuid(), "tok-abc123");

        Assert.True(pref.EmailShowtimeReminders);
        Assert.False(pref.EmailPromotions);
        Assert.Null(pref.MarketingConsentAt);

        pref.UpdatePreferences(true, true, true, true, true, cookieConsentGranted: true, now);
        Assert.NotNull(pref.MarketingConsentAt);
        Assert.NotNull(pref.CookieConsentAt);

        pref.UnsubscribeMarketingEmails(now.AddHours(1));
        Assert.False(pref.EmailPromotions);
        Assert.False(pref.EmailNewReleases);
        Assert.Null(pref.MarketingConsentAt);
    }

    [Fact]
    public void ContactMessage_WithTicketCode_StoresNormalizedCodeAndReply()
    {
        var now = DateTimeOffset.UtcNow;
        var ticket = new ContactMessage("Nguyen Van A", "Test@Example.com", "0901234567", "Hỗ trợ vé", "Tôi cần đổi hóa đơn", "cs-20261209-ab12", Guid.NewGuid());
        Assert.Equal("CS-20261209-AB12", ticket.TicketCode);
        Assert.Equal("test@example.com", ticket.Email);
        Assert.Equal("New", ticket.Status);

        ticket.Reply("Đã xử lý xong hóa đơn cho bạn.", now);
        Assert.Equal("Resolved", ticket.Status);
        Assert.NotNull(ticket.RepliedAt);
    }
}
