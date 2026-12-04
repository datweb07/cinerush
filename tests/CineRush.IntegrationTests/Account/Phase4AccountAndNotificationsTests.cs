using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Notifications;
using CineRush.Domain.Entities;
using CineRush.Infrastructure.Identity;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Account;

public sealed class Phase4AccountAndNotificationsTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public Phase4AccountAndNotificationsTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task NotificationsApi_ListsPersistedNotifications_AndMarksReadAndReadAll()
    {
        using var client = _factory.CreateClient();

        var email = $"phase4-notif-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Phase 4 Notif User"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(auth);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        // Seed 2 notifications for this user via INotificationService
        Guid userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == email);
            userId = user.Id;

            var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
            await notifService.CreateAsync(userId, "BookingConfirmed", "Đặt vé thành công", "Đơn vé CR-P4-001 đã xác nhận.", "/Bookings/MyBookings");
            await notifService.CreateAsync(userId, "TicketsReady", "Vé QR đã sẵn sàng", "Vé điện tử đã sẵn sàng.", "/Bookings/MyBookings");
        }

        var listRes = await client.GetAsync("/api/v1/notifications?take=10");
        listRes.EnsureSuccessStatusCode();
        var list = await listRes.Content.ReadFromJsonAsync<NotificationListResponse>();
        Assert.NotNull(list);
        Assert.Equal(2, list!.UnreadCount);
        Assert.Equal(2, list.Items.Count);

        // Mark first notification read
        var firstId = list.Items.First().Id;
        var markRes = await client.PostAsync($"/api/v1/notifications/{firstId}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, markRes.StatusCode);

        var afterOne = await client.GetFromJsonAsync<NotificationListResponse>("/api/v1/notifications?take=10");
        Assert.NotNull(afterOne);
        Assert.Equal(1, afterOne!.UnreadCount);

        // Mark all read
        var markAllRes = await client.PostAsync("/api/v1/notifications/read-all", null);
        Assert.Equal(HttpStatusCode.NoContent, markAllRes.StatusCode);

        var afterAll = await client.GetFromJsonAsync<NotificationListResponse>("/api/v1/notifications?take=10");
        Assert.NotNull(afterAll);
        Assert.Equal(0, afterAll!.UnreadCount);
        Assert.All(afterAll.Items, i => Assert.True(i.IsRead));
    }

    [Fact]
    public async Task AuthLogin_RecordsDeviceMetadataOnRefreshToken_AndEmailVerificationWorks()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0");

        var email = $"phase4-acc-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Phase 4 Account User"));
        regRes.EnsureSuccessStatusCode();

        // Verify RefreshToken saved DeviceInfo & prepare email verification token
        Guid userId;
        string encodedToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == email);
            userId = user.Id;
            var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.UserId == user.Id);
            Assert.NotNull(token);
            Assert.False(string.IsNullOrWhiteSpace(token!.DeviceInfo));
            Assert.Contains("Chrome", token.DeviceInfo!, StringComparison.OrdinalIgnoreCase);

            // Simulate unconfirmed email and generate token
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            user.EmailConfirmed = false;
            await userManager.UpdateAsync(user);

            var rawToken = await userManager.GenerateEmailConfirmationTokenAsync(user);
            encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
        }

        var verifyRes = await client.GetAsync($"/Account/VerifyEmail?userId={userId}&token={Uri.EscapeDataString(encodedToken)}");
        Assert.True(verifyRes.StatusCode is HttpStatusCode.OK or HttpStatusCode.Redirect);

        using (var checkScope = _factory.Services.CreateScope())
        {
            var userManager = checkScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var refreshedUser = await userManager.FindByIdAsync(userId.ToString());
            Assert.NotNull(refreshedUser);
            Assert.True(refreshedUser!.EmailConfirmed);
        }
    }

    [Fact]
    public async Task AccountPublicPages_ForgotPasswordAndLogin_RenderVietnameseUi()
    {
        using var client = _factory.CreateClient();

        var loginHtml = await client.GetStringAsync("/Account/Login");
        Assert.Contains("Quên mật khẩu?", loginHtml, StringComparison.Ordinal);

        var forgotHtml = await client.GetStringAsync("/Account/ForgotPassword");
        Assert.Contains("Đặt lại mật khẩu", forgotHtml, StringComparison.OrdinalIgnoreCase);
    }
}
