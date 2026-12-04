using CineRush.Domain.Common;
using CineRush.Domain.Entities;

namespace CineRush.UnitTests.Domain;

public sealed class NotificationTests
{
    [Fact]
    public void Constructor_Throws_WhenTitleOrMessageIsEmpty()
    {
        var userId = Guid.NewGuid();

        Assert.Throws<DomainException>(() => new Notification(userId, "BookingConfirmed", " ", "Nội dung"));
        Assert.Throws<DomainException>(() => new Notification(userId, "BookingConfirmed", "Tiêu đề", ""));
    }

    [Fact]
    public void MarkRead_IsIdempotent_AndPreservesFirstReadTimestamp()
    {
        var notification = new Notification(
            Guid.NewGuid(),
            "BookingConfirmed",
            "Đặt vé thành công",
            "Đơn vé CR-001 đã xác nhận",
            "/Bookings/Confirmation/123");

        Assert.False(notification.IsRead);
        Assert.Null(notification.ReadAt);

        var firstRead = DateTimeOffset.UtcNow;
        notification.MarkRead(firstRead);

        Assert.True(notification.IsRead);
        Assert.Equal(firstRead, notification.ReadAt);

        notification.MarkRead(firstRead.AddMinutes(5));
        Assert.Equal(firstRead, notification.ReadAt);
    }

    [Fact]
    public void RefreshToken_CapturesDeviceAndIpMetadata()
    {
        var token = new RefreshToken(
            Guid.NewGuid(),
            "hashed-token-value",
            DateTimeOffset.UtcNow.AddDays(7),
            deviceInfo: "Chrome trên Windows",
            ipAddress: "203.0.113.10");

        Assert.Equal("Chrome trên Windows", token.DeviceInfo);
        Assert.Equal("203.0.113.10", token.IpAddress);
        Assert.True(token.IsActive(DateTimeOffset.UtcNow));
    }
}
