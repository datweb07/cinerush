using CineRush.Domain.Common;
using CineRush.Domain.Entities;

namespace CineRush.UnitTests.Domain;

public sealed class CmsAndSettingsDomainTests
{
    [Fact]
    public void Banner_And_FaqItem_ValidateRequiredFields()
    {
        Assert.Throws<DomainException>(() => new Banner(" ", null, "https://img"));
        Assert.Throws<DomainException>(() => new Banner("Title", null, " "));
        Assert.Throws<DomainException>(() => new FaqItem("Chung", " ", "Answer"));
        Assert.Throws<DomainException>(() => new FaqItem("Chung", "Question", " "));

        var banner = new Banner("Ưu đãi cuối tuần", "Giảm 20%", "https://cdn.test/b.jpg", "/Movies");
        banner.SetActive(false, DateTimeOffset.UtcNow);
        Assert.False(banner.IsActive);
    }

    [Fact]
    public void CmsPage_NormalizesSlug_AndUpdatesContent()
    {
        var page = new CmsPage(" Gioi-Thieu ", "Giới thiệu", "Nội dung ban đầu");
        Assert.Equal("gioi-thieu", page.Slug);
        Assert.True(page.IsPublished);

        page.Update("Giới thiệu mới", "Nội dung cập nhật", false, DateTimeOffset.UtcNow);
        Assert.Equal("Giới thiệu mới", page.Title);
        Assert.False(page.IsPublished);
    }

    [Fact]
    public void ContactMessage_Reply_MarksResolved()
    {
        var msg = new ContactMessage("Nguyễn Văn A", "Test@Example.com", null, "Hỏi về vé", "Cho mình hỏi...");
        Assert.Equal("test@example.com", msg.Email);
        Assert.Equal("New", msg.Status);

        var repliedAt = DateTimeOffset.UtcNow;
        msg.Reply("Chào bạn, vé của bạn đã được xác nhận.", repliedAt);
        Assert.Equal("Resolved", msg.Status);
        Assert.Equal(repliedAt, msg.RepliedAt);
    }

    [Fact]
    public void SystemSetting_UpdateValue_Works()
    {
        var setting = new SystemSetting("Booking.SeatHoldMinutes", "8", "Booking", "Hold duration");
        setting.UpdateValue("10", DateTimeOffset.UtcNow);
        Assert.Equal("10", setting.Value);
    }
}
