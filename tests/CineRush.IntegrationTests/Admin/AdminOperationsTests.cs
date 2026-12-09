using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Admin;
using CineRush.Application.Auth.DTOs;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Admin;

public sealed class AdminOperationsTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public AdminOperationsTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AdminP0_Dashboard_PricingRule_BulkShowtimes_Food_Csv_AndAuditLogs_WorkEndToEnd()
    {
        using var client = _factory.CreateClient();

        // Login as seeded admin
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("admin@cinerush.local", "Admin@123456"));
        loginRes.EnsureSuccessStatusCode();
        var auth = await loginRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        // 1. Enhanced dashboard with date range & period comparison
        var dashboard = await client.GetFromJsonAsync<AdminEnhancedDashboardDto>("/api/v1/admin/ops/dashboard");
        Assert.NotNull(dashboard);
        Assert.NotEmpty(dashboard!.RevenueByDay);
        Assert.NotEmpty(dashboard.BookingStatusBreakdown);

        // 2. Create a PricingRule for evening prime time (18:00-23:00 -> x1.2)
        var ruleRes = await client.PostAsJsonAsync("/api/v1/admin/ops/pricing-rules",
            new CreatePricingRuleRequest("Prime Evening Test", false, 18, 23, 1.2m, 0m, 50));
        ruleRes.EnsureSuccessStatusCode();
        var rule = await ruleRes.Content.ReadFromJsonAsync<PricingRuleDto>();
        Assert.NotNull(rule);

        // 3. Pick movie & auditorium, bulk create showtimes 10 days from now
        Guid movieId;
        Guid auditoriumId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            movieId = await db.Movies.Select(m => m.Id).FirstAsync();
            auditoriumId = await db.Auditoriums.Select(a => a.Id).FirstAsync();
        }

        var startDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));
        var endDate = startDate.AddDays(1);
        var bulkReq = new BulkCreateShowtimesRequest(
            movieId,
            auditoriumId,
            startDate,
            endDate,
            ["10:00", "19:00"],
            BasePrice: 100_000m,
            ApplyPricingRules: true);

        var bulkRes1 = await client.PostAsJsonAsync("/api/v1/admin/ops/showtimes/bulk", bulkReq);
        bulkRes1.EnsureSuccessStatusCode();
        var bulk1 = await bulkRes1.Content.ReadFromJsonAsync<BulkCreateShowtimesResult>();
        Assert.NotNull(bulk1);
        Assert.Equal(4, bulk1!.CreatedCount);
        Assert.Equal(0, bulk1.SkippedOverlapCount);
        // Evening slots should have 120,000đ applied by PricingRule
        Assert.Contains(bulk1.CreatedShowtimes, s => s.BasePrice == 120_000m);
        Assert.Contains(bulk1.CreatedShowtimes, s => s.BasePrice == 100_000m);

        // Re-running identical bulk request must skip all 4 overlapping slots
        var bulkRes2 = await client.PostAsJsonAsync("/api/v1/admin/ops/showtimes/bulk", bulkReq);
        bulkRes2.EnsureSuccessStatusCode();
        var bulk2 = await bulkRes2.Content.ReadFromJsonAsync<BulkCreateShowtimesResult>();
        Assert.Equal(0, bulk2!.CreatedCount);
        Assert.Equal(4, bulk2.SkippedOverlapCount);

        // 4. Create F&B item & verify list
        var foodRes = await client.PostAsJsonAsync("/api/v1/admin/ops/food",
            new AdminFoodItemRequest("Combo Phase 6 Test", "Bắp phô mai + 2 nước", "Combo", 129_000m, null, 99, true));
        foodRes.EnsureSuccessStatusCode();
        var foodList = await client.GetFromJsonAsync<AdminFoodItemDto[]>("/api/v1/admin/ops/food");
        Assert.Contains(foodList!, f => f.Name == "Combo Phase 6 Test");

        // 5. Export Bookings CSV
        var csvRes = await client.GetAsync("/api/v1/admin/ops/bookings/csv");
        csvRes.EnsureSuccessStatusCode();
        Assert.Contains("text/csv", csvRes.Content.Headers.ContentType?.MediaType ?? string.Empty);
        var csvText = await csvRes.Content.ReadAsStringAsync();
        Assert.Contains("BookingCode,CreatedAt,MovieTitle", csvText);

        // 6. Verify AuditLogs recorded our actions
        var logs = await client.GetFromJsonAsync<AuditLogDto[]>("/api/v1/admin/ops/audit-logs?take=20");
        Assert.NotNull(logs);
        Assert.Contains(logs!, l => l.Action == "PricingRule.Create");
        Assert.Contains(logs!, l => l.Action == "Showtime.BulkCreate");
        Assert.Contains(logs!, l => l.Action == "FoodItem.Create");
    }
}
