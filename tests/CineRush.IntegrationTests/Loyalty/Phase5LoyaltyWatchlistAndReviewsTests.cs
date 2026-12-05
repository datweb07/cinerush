using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Loyalty;
using CineRush.Application.Movies.DTOs;
using CineRush.Application.Reviews;
using CineRush.Application.Watchlist;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Loyalty;

public sealed class Phase5LoyaltyWatchlistAndReviewsTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public Phase5LoyaltyWatchlistAndReviewsTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RedeemPoints_UnderConcurrentRequests_AllowsOnlyOneRedemption_AndNeverGoesNegative()
    {
        using var setupClient = _factory.CreateClient();
        var email = $"phase5-conc-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await setupClient.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Concurrency Loyalty User"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(auth);

        // Credit exactly 100 points (enough for only 1 redemption of 100 points)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == email);
            user.LoyaltyPoints = 100;
            user.LifetimeLoyaltyPoints = 100;
            await db.SaveChangesAsync();
        }

        // Fire 5 parallel redeem requests with distinct Idempotency-Keys
        var tasks = Enumerable.Range(0, 5).Select(async i =>
        {
            using var client = _factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/loyalty/redeem")
            {
                Content = JsonContent.Create(new RedeemPointsRequest(100))
            };
            req.Headers.Add("Idempotency-Key", $"conc-{i}-{Guid.NewGuid():N}");
            return await client.SendAsync(req);
        }).ToArray();

        var responses = await Task.WhenAll(tasks);

        var successCount = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        var rejectedCount = responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest);

        Assert.Equal(1, successCount);
        Assert.Equal(4, rejectedCount);

        // Verify final balance is exactly 0 (never negative)
        setupClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var summary = await setupClient.GetFromJsonAsync<LoyaltySummaryDto>("/api/v1/loyalty/summary");
        Assert.NotNull(summary);
        Assert.Equal(0, summary!.CurrentPoints);
    }

    [Fact]
    public async Task RedeemPoints_WithSameIdempotencyKey_IsIdempotent_AndDoesNotDoubleSpend()
    {
        using var client = _factory.CreateClient();
        var email = $"phase5-idemp-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Idempotent Loyalty User"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == email);
            user.LoyaltyPoints = 200;
            user.LifetimeLoyaltyPoints = 200;
            await db.SaveChangesAsync();
        }

        var sharedKey = $"same-key-{Guid.NewGuid():N}";

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/loyalty/redeem")
        {
            Content = JsonContent.Create(new RedeemPointsRequest(100))
        };
        req1.Headers.Add("Idempotency-Key", sharedKey);
        var res1 = await client.SendAsync(req1);
        res1.EnsureSuccessStatusCode();
        var body1 = await res1.Content.ReadFromJsonAsync<RedeemPointsResponse>();

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/loyalty/redeem")
        {
            Content = JsonContent.Create(new RedeemPointsRequest(100))
        };
        req2.Headers.Add("Idempotency-Key", sharedKey);
        var res2 = await client.SendAsync(req2);
        res2.EnsureSuccessStatusCode();
        var body2 = await res2.Content.ReadFromJsonAsync<RedeemPointsResponse>();

        Assert.NotNull(body1);
        Assert.NotNull(body2);
        Assert.Equal(body1!.Voucher.Code, body2!.Voucher.Code);
        Assert.Equal(100, body2.RemainingPoints);
    }

    [Fact]
    public async Task Watchlist_VoucherWallet_ReviewReport_AndRecommendations_WorkEndToEnd()
    {
        using var client = _factory.CreateClient();
        var email = $"phase5-e2e-{Guid.NewGuid():N}@cinerush.test";
        var regRes = await client.PostAsJsonAsync("/api/v1/auth/register",
            new RegisterRequest(email, "Strong@123", "Strong@123", "Phase 5 E2E User"));
        regRes.EnsureSuccessStatusCode();
        var auth = await regRes.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        Guid movieId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            movieId = await db.Movies.Select(m => m.Id).FirstAsync();
        }

        // 1. Watchlist toggle on + list + toggle off
        var toggleOn = await client.PostAsync($"/api/v1/watchlist/{movieId}/toggle?notifyOnRelease=true", null);
        toggleOn.EnsureSuccessStatusCode();
        var toggleOnBody = await toggleOn.Content.ReadFromJsonAsync<ToggleWatchlistResult>();
        Assert.True(toggleOnBody!.IsInWatchlist);

        var watchlist = await client.GetFromJsonAsync<WatchlistItemDto[]>("/api/v1/watchlist");
        Assert.NotNull(watchlist);
        Assert.Contains(watchlist!, w => w.MovieId == movieId);

        // 2. Claim seeded voucher into personal wallet
        var claimRes = await client.PostAsJsonAsync("/api/v1/vouchers/claim", new ClaimVoucherRequest("WELCOME20"));
        claimRes.EnsureSuccessStatusCode();
        var wallet = await client.GetFromJsonAsync<UserVoucherDto[]>("/api/v1/vouchers/wallet");
        Assert.NotNull(wallet);
        Assert.Contains(wallet!, v => v.Code == "WELCOME20");

        // 3. Submit review & report it (duplicate report rejected)
        var reviewRes = await client.PostAsJsonAsync($"/api/v1/movies/{movieId}/reviews",
            new UpsertReviewRequest(4, "Phim rất cuốn, âm thanh sống động!"));
        reviewRes.EnsureSuccessStatusCode();
        var review = await reviewRes.Content.ReadFromJsonAsync<MovieReviewDto>();
        Assert.NotNull(review);

        var report1 = await client.PostAsJsonAsync(
            $"/api/v1/movies/{movieId}/reviews/{review!.Id}/report",
            new ReportReviewRequest("Nội dung nghi ngờ spoiler"));
        Assert.Equal(HttpStatusCode.NoContent, report1.StatusCode);

        var report2 = await client.PostAsJsonAsync(
            $"/api/v1/movies/{movieId}/reviews/{review.Id}/report",
            new ReportReviewRequest("Báo cáo lần 2"));
        Assert.Equal(HttpStatusCode.BadRequest, report2.StatusCode);

        // 4. Rule-based movie recommendations (Redis cached)
        var recommended = await client.GetFromJsonAsync<MovieSummaryDto[]>($"/api/v1/movies/recommended?excludeMovieId={movieId}&take=4");
        Assert.NotNull(recommended);
        Assert.NotEmpty(recommended!);
        Assert.DoesNotContain(recommended!, m => m.Id == movieId);
    }
}
