using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Account;
using CineRush.Application.Auth.DTOs;
using CineRush.IntegrationTests.Infrastructure;

namespace CineRush.IntegrationTests.Account;

public sealed class PrivacyAndSupportWorkflowTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public PrivacyAndSupportWorkflowTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task NotificationPreferences_Unsubscribe_DataExport_Anonymize_LegalPages_And_SupportTicket_WorkEndToEnd()
    {
        using var client = _factory.CreateClient();

        // 1. Legal CMS pages return 200 OK
        foreach (var slug in new[] { "quy-dinh-do-tuoi", "quy-dinh-do-an-mang-vao", "bao-ve-du-lieu-ca-nhan", "khuyen-mai" })
        {
            var pageRes = await client.GetAsync($"/trang/{slug}");
            Assert.Equal(HttpStatusCode.OK, pageRes.StatusCode);
        }

        // 2. Register fresh customer for privacy & anonymization flow
        var email = $"privacy-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Privacy Tester"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        // 3. Get & Update Notification Preferences + 1-click Unsubscribe by token
        var prefRes = await client.PutAsJsonAsync("/api/v1/account/notification-preferences",
            new UpdateNotificationPreferenceRequest(true, true, true, true, true, CookieConsentGranted: true));
        Assert.Equal(HttpStatusCode.OK, prefRes.StatusCode);
        var pref = await prefRes.Content.ReadFromJsonAsync<NotificationPreferenceDto>();
        Assert.NotNull(pref);
        Assert.True(pref!.EmailPromotions);
        Assert.NotNull(pref.MarketingConsentAt);

        using var anonClient = _factory.CreateClient();
        var unsubRes = await anonClient.GetAsync($"/api/v1/account/unsubscribe?token={Uri.EscapeDataString(pref.UnsubscribeToken)}");
        Assert.Equal(HttpStatusCode.OK, unsubRes.StatusCode);

        var prefAfterUnsub = await client.GetFromJsonAsync<NotificationPreferenceDto>("/api/v1/account/notification-preferences");
        Assert.False(prefAfterUnsub!.EmailPromotions);

        // 4. Support Ticket Creation + Anonymous Lookup by TicketCode + Email
        var ticketRes = await client.PostAsJsonAsync("/api/v1/support/tickets",
            new CreateSupportTicketRequest("Privacy Tester", email, "0901234567", "Hỏi về quy định độ tuổi", "Cho mình hỏi về phim T16."));
        Assert.Equal(HttpStatusCode.OK, ticketRes.StatusCode);
        var ticket = await ticketRes.Content.ReadFromJsonAsync<SupportTicketDto>();
        Assert.StartsWith("CS-", ticket!.TicketCode);

        var lookupRes = await anonClient.GetAsync($"/api/v1/support/tickets/{ticket.TicketCode}?email={Uri.EscapeDataString(email)}");
        Assert.Equal(HttpStatusCode.OK, lookupRes.StatusCode);

        // 5. Personal Data Export (Decree 13/2023/ND-CP)
        var exportRes = await client.GetAsync("/api/v1/account/personal-data/export");
        Assert.Equal(HttpStatusCode.OK, exportRes.StatusCode);
        var exportJson = await exportRes.Content.ReadAsStringAsync();
        Assert.Contains("13/2023", exportJson);

        // 6. Account Anonymization -> PII wiped, account locked
        var anonRes = await client.PostAsync("/api/v1/account/anonymize", null);
        Assert.Equal(HttpStatusCode.OK, anonRes.StatusCode);

        var reloginRes = await anonClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "Strong@123"));
        Assert.Equal(HttpStatusCode.Unauthorized, reloginRes.StatusCode);
    }
}
