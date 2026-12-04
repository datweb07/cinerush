using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Auth.DTOs;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.Interfaces;
using CineRush.IntegrationTests.Infrastructure;
using CineRush.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Web;

public sealed class ImageUrlHelperTests
{
    [Fact]
    public void Optimize_CloudinaryUrl_InjectsAutoFormatQualityAndWidth()
    {
        var input = "https://res.cloudinary.com/demo/image/upload/v1234/posters/movie.jpg";
        var optimized = ImageUrlHelper.Optimize(input, 480);

        Assert.Equal(
            "https://res.cloudinary.com/demo/image/upload/f_auto,q_auto,w_480,c_limit/v1234/posters/movie.jpg",
            optimized);

        var srcSet = ImageUrlHelper.BuildSrcSet(input);
        Assert.NotNull(srcSet);
        Assert.Contains("w_320", srcSet);
        Assert.Contains("w_480", srcSet);
        Assert.Contains("w_720", srcSet);
    }

    [Fact]
    public void Optimize_NonCloudinaryUrl_PassesThroughUntouched()
    {
        var input = "https://cdn.example.com/posters/movie.jpg";
        Assert.Equal(input, ImageUrlHelper.Optimize(input, 480));
        Assert.Null(ImageUrlHelper.BuildSrcSet(input));
    }
}

public sealed class Phase1HomepageAndCleanupTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public Phase1HomepageAndCleanupTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Homepage_RendersCinemaContent_WithoutTechnicalOrDemoJargon()
    {
        using var client = _factory.CreateClient();
        var res = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var html = await res.Content.ReadAsStringAsync();

        Assert.Contains("Phim đang chiếu", html);
        Assert.Contains("Phim sắp chiếu", html);
        Assert.Contains("quickBookingForm", html);
        Assert.Contains("Hệ thống rạp CineRush", html);

        Assert.DoesNotContain("High-Concurrency Booking Engine", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Zero double-booking", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("atomic seat holds", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Lock Strategy", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("System/Perf", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HomePageData_UsesRedisCacheAside_AndReturnsSeededSections()
    {
        using var scope = _factory.Services.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        var catalog = scope.ServiceProvider.GetRequiredService<IMovieCatalogService>();

        await cache.InvalidateNamespaceAsync("movies");
        var before = cache.GetStats();

        var first = await catalog.GetHomePageDataAsync();
        Assert.NotEmpty(first.FeaturedMovies);
        Assert.NotEmpty(first.NowShowing);
        Assert.NotEmpty(first.ComingSoon);
        Assert.NotEmpty(first.PopularMovies);
        Assert.NotEmpty(first.ActivePromotions);
        Assert.NotEmpty(first.ActiveCinemas);

        _ = await catalog.GetHomePageDataAsync();
        var after = cache.GetStats();

        Assert.True(after.Hits > before.Hits, $"Expected homepage cache hit count to increase (before={before.Hits}, after={after.Hits})");
    }

    [Fact]
    public async Task SystemMonitorUi_RemovedFromStaff_AndRestrictedToAdminOnly()
    {
        var staffToken = await LoginAsync("staff@cinerush.local", "Staff@123456");
        var adminToken = await LoginAsync("admin@cinerush.local", "Admin@123456");

        using var noRedirectClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // Anonymous cannot access Admin SystemMonitor
        var anonRes = await noRedirectClient.GetAsync("/Admin/SystemMonitor");
        Assert.True(anonRes.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Unauthorized);

        // Staff gets 404 on old Staff/SystemPerformance route & 403 on Admin/SystemMonitor
        noRedirectClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
        var oldStaffRes = await noRedirectClient.GetAsync("/Staff/SystemPerformance");
        Assert.Equal(HttpStatusCode.NotFound, oldStaffRes.StatusCode);

        var staffAdminRes = await noRedirectClient.GetAsync("/Admin/SystemMonitor");
        Assert.Equal(HttpStatusCode.Forbidden, staffAdminRes.StatusCode);

        // Admin gets 200 OK on Admin/SystemMonitor
        noRedirectClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var adminOkRes = await noRedirectClient.GetAsync("/Admin/SystemMonitor");
        Assert.Equal(HttpStatusCode.OK, adminOkRes.StatusCode);
        var html = await adminOkRes.Content.ReadAsStringAsync();
        Assert.Contains("Giám sát hệ thống", html);
    }

    [Fact]
    public async Task Branded404Page_RendersForMvc_WhileApiStillReturnsProblemDetailsJson()
    {
        using var client = _factory.CreateClient();

        var mvcRes = await client.GetAsync("/trang-khong-ton-tai-xyz");
        Assert.Equal(HttpStatusCode.NotFound, mvcRes.StatusCode);
        var html = await mvcRes.Content.ReadAsStringAsync();
        Assert.Contains("Không tìm thấy trang", html);

        var apiRes = await client.GetAsync($"/api/v1/movies/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, apiRes.StatusCode);
        var apiMediaType = apiRes.Content.Headers.ContentType?.MediaType;
        Assert.True(
            apiMediaType is "application/problem+json" or "application/json",
            $"Expected JSON ProblemDetails response for API 404, got '{apiMediaType}'.");
        var apiBody = await apiRes.Content.ReadAsStringAsync();
        Assert.Contains("MOVIE_NOT_FOUND", apiBody);
        Assert.Contains("traceId", apiBody);
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        using var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        res.EnsureSuccessStatusCode();
        var auth = await res.Content.ReadFromJsonAsync<AuthTokenResponse>();
        return auth!.AccessToken;
    }
}
