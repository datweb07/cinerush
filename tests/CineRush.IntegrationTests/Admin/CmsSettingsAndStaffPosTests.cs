using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Admin;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Bookings.DTOs;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Admin;

public sealed class CmsSettingsAndStaffPosTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public CmsSettingsAndStaffPosTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PublicCmsAndFaq_AdminSettingsAndDlq_AndStaffPosCounterSale_WorkEndToEnd()
    {
        using var client = _factory.CreateClient();

        // 1. Public CMS static page & FAQ render 200 OK
        var aboutHtml = await client.GetStringAsync("/trang/gioi-thieu");
        Assert.Contains("Giới thiệu CineRush", aboutHtml);

        var faqHtml = await client.GetStringAsync("/faq");
        Assert.Contains("Câu hỏi thường gặp", faqHtml);

        var contactHtml = await client.GetStringAsync("/lien-he");
        Assert.Contains("Liên hệ CineRush", contactHtml);

        // 2. Admin login -> Settings, Revenue CSV, Banner, DLQ peek
        var adminLogin = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("admin@cinerush.local", "Admin@123456"));
        adminLogin.EnsureSuccessStatusCode();
        var adminAuth = await adminLogin.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth!.AccessToken);

        var settings = await client.GetFromJsonAsync<SystemSettingDto[]>("/api/v1/admin/ops/settings");
        Assert.NotNull(settings);
        Assert.Contains(settings!, s => s.Key == "Booking.SeatHoldMinutes");

        var updateSettingRes = await client.PutAsJsonAsync("/api/v1/admin/ops/settings/Booking.SeatHoldMinutes",
            new Dictionary<string, string> { ["value"] = "9" });
        Assert.Equal(HttpStatusCode.NoContent, updateSettingRes.StatusCode);

        var revCsvRes = await client.GetAsync("/api/v1/admin/ops/reports/revenue-csv");
        revCsvRes.EnsureSuccessStatusCode();
        var revCsv = await revCsvRes.Content.ReadAsStringAsync();
        Assert.Contains("Bao cao doanh thu CineRush", revCsv);

        var dlq = await client.GetFromJsonAsync<DlqSnapshotDto>("/api/v1/system/dlq");
        Assert.NotNull(dlq);

        // 3. Staff login -> Today stats & Counter POS ticket sale (reusing ISeatHoldStrategy + IBookingService)
        using var staffClient = _factory.CreateClient();
        var staffLogin = await staffClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("staff@cinerush.local", "Staff@123456"));
        staffLogin.EnsureSuccessStatusCode();
        var staffAuth = await staffLogin.Content.ReadFromJsonAsync<AuthTokenResponse>();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffAuth!.AccessToken);

        var todayStats = await staffClient.GetFromJsonAsync<StaffShowtimeCheckInStatDto[]>("/api/v1/staff/today-stats");
        Assert.NotNull(todayStats);

        Guid showtimeId;
        Guid availableSeatId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var minStartsAt = DateTimeOffset.UtcNow.AddHours(3);
            var seat = await db.ShowtimeSeats
                .AsNoTracking()
                .Where(ss => ss.Status == ShowtimeSeatStatus.Available &&
                             ss.Showtime.Status == ShowtimeStatus.Scheduled &&
                             ss.Showtime.StartsAt > minStartsAt)
                .OrderByDescending(ss => ss.Showtime.StartsAt)
                .ThenBy(ss => ss.Id)
                .FirstAsync();
            showtimeId = seat.ShowtimeId;
            availableSeatId = seat.Id;
        }

        var posRes = await staffClient.PostAsJsonAsync("/api/v1/staff/pos/sell",
            new StaffPosSaleRequest(showtimeId, [availableSeatId], "POS-Cash"));
        posRes.EnsureSuccessStatusCode();
        var posBooking = await posRes.Content.ReadFromJsonAsync<BookingDetailDto>();
        Assert.NotNull(posBooking);
        Assert.Equal(BookingStatus.Confirmed, posBooking!.Status);
        Assert.NotEmpty(posBooking.Tickets);
        Assert.Equal("POS-Cash", posBooking.LatestPayment?.PaymentMethod);
    }
}
