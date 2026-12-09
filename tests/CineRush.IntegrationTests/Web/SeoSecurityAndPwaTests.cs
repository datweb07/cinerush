using System.Net;
using CineRush.Infrastructure.External;
using CineRush.IntegrationTests.Infrastructure;

namespace CineRush.IntegrationTests.Web;

public sealed class EmailTemplateBuilderTests
{
    [Fact]
    public void EmailTemplateBuilder_RendersBrandedHtml_AndEscapesUserInput()
    {
        var html = EmailTemplateBuilder.BuildShowtimeReminder2h(
            "<b>Dat</b>",
            "CR-2026-0001",
            "Dune",
            "CineRush Q1",
            "Hall 1",
            DateTimeOffset.UtcNow.AddHours(2),
            "A1, A2");

        Assert.Contains(">CineRush</span>", html);
        Assert.DoesNotContain("#e50914", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;b&gt;Dat&lt;/b&gt;", html);
        Assert.DoesNotContain("<b>Dat</b>", html);
    }
}

public sealed class SeoSecurityAndPwaTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public SeoSecurityAndPwaTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SeoEndpoints_SecurityHeaders_AndPwaManifest_WorkCorrectly()
    {
        using var client = _factory.CreateClient();

        // 1. robots.txt
        var robotsRes = await client.GetAsync("/robots.txt");
        robotsRes.EnsureSuccessStatusCode();
        var robots = await robotsRes.Content.ReadAsStringAsync();
        Assert.Contains("Disallow: /Admin/", robots);
        Assert.Contains("Sitemap:", robots);

        // 2. sitemap.xml
        var sitemapRes = await client.GetAsync("/sitemap.xml");
        sitemapRes.EnsureSuccessStatusCode();
        var sitemap = await sitemapRes.Content.ReadAsStringAsync();
        Assert.Contains("<urlset", sitemap);
        Assert.Contains("/phim/", sitemap);

        // 3. Homepage Security Headers, OpenGraph, Canonical, Manifest & Cookie Consent
        var homeRes = await client.GetAsync("/");
        homeRes.EnsureSuccessStatusCode();
        Assert.Equal("nosniff", homeRes.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", homeRes.Headers.GetValues("X-Frame-Options").Single());
        Assert.True(homeRes.Headers.Contains("Content-Security-Policy"));

        var homeHtml = await homeRes.Content.ReadAsStringAsync();
        Assert.Contains("rel=\"canonical\"", homeHtml);
        Assert.Contains("property=\"og:title\"", homeHtml);
        Assert.Contains("rel=\"manifest\"", homeHtml);
        Assert.Contains("cookieConsentBanner", homeHtml);

        // 4. PWA manifest & offline page
        var manifestRes = await client.GetAsync("/manifest.json");
        Assert.Equal(HttpStatusCode.OK, manifestRes.StatusCode);
        var manifest = await manifestRes.Content.ReadAsStringAsync();
        Assert.Contains("CineRush", manifest);

        var offlineRes = await client.GetAsync("/offline.html");
        Assert.Equal(HttpStatusCode.OK, offlineRes.StatusCode);
    }
}
