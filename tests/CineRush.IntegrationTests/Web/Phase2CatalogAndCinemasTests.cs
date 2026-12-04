using System.Net;
using System.Net.Http.Json;
using CineRush.Application.Cinemas;
using CineRush.Application.Movies.DTOs;
using CineRush.IntegrationTests.Infrastructure;
using CineRush.Web.Infrastructure;

namespace CineRush.IntegrationTests.Web;

public sealed class MediaEmbedHelperTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=zSWdZVtXT7E", "https://www.youtube-nocookie.com/embed/zSWdZVtXT7E?rel=0&autoplay=1")]
    [InlineData("https://youtu.be/EXeTwQWrcwY", "https://www.youtube-nocookie.com/embed/EXeTwQWrcwY?rel=0&autoplay=1")]
    [InlineData("https://www.youtube-nocookie.com/embed/YoHD9XEInc0", "https://www.youtube-nocookie.com/embed/YoHD9XEInc0?rel=0&autoplay=1")]
    public void BuildYouTubeNoCookieEmbedUrl_ValidUrls_ReturnsSafeEmbed(string input, string expected)
    {
        Assert.Equal(expected, MediaEmbedHelper.BuildYouTubeNoCookieEmbedUrl(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://evil.example.com/watch?v=zSWdZVtXT7E")]
    [InlineData("https://www.youtube.com/watch?v=invalid")]
    public void BuildYouTubeNoCookieEmbedUrl_InvalidOrUnsafeUrls_ReturnsNull(string input)
    {
        Assert.Null(MediaEmbedHelper.BuildYouTubeNoCookieEmbedUrl(input));
    }

    [Fact]
    public void BuildOpenStreetMapEmbedUrl_ValidCoordinates_ReturnsIframeUrl()
    {
        var url = MediaEmbedHelper.BuildOpenStreetMapEmbedUrl(10.7745, 106.7037);
        Assert.NotNull(url);
        Assert.StartsWith("https://www.openstreetmap.org/export/embed.html?bbox=", url);
        Assert.Contains("marker=10.774500%2C106.703700", url);
    }
}

public sealed class Phase2CatalogAndCinemasTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public Phase2CatalogAndCinemasTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SuggestMovies_UsesFtsAndPgTrgm_FindsByDirectorAndTypo()
    {
        using var client = _factory.CreateClient();

        var ftsRes = await client.GetAsync("/api/v1/movies/suggest?q=Christopher");
        ftsRes.EnsureSuccessStatusCode();
        var ftsItems = await ftsRes.Content.ReadFromJsonAsync<MovieSuggestionDto[]>();
        Assert.NotNull(ftsItems);
        Assert.Contains(ftsItems!, m => m.Slug == "interstellar-horizon");

        var typoRes = await client.GetAsync("/api/v1/movies/suggest?q=Interstelar");
        typoRes.EnsureSuccessStatusCode();
        var typoItems = await typoRes.Content.ReadFromJsonAsync<MovieSuggestionDto[]>();
        Assert.NotNull(typoItems);
        Assert.Contains(typoItems!, m => m.Slug == "interstellar-horizon");
    }

    [Fact]
    public async Task MoviesCatalog_FiltersByFormatRatingLanguageAndSort_AndSupportsCursor()
    {
        using var client = _factory.CreateClient();

        var imaxRes = await client.GetAsync("/api/v1/movies?format=IMAX&bypassCache=true");
        imaxRes.EnsureSuccessStatusCode();
        var imax = await imaxRes.Content.ReadFromJsonAsync<PagedResult<MovieSummaryDto>>();
        Assert.NotNull(imax);
        Assert.NotEmpty(imax!.Items);
        Assert.All(imax.Items, m => Assert.Contains("IMAX", m.Format, StringComparison.OrdinalIgnoreCase));

        var ratingRes = await client.GetAsync("/api/v1/movies?ratingLabel=P&bypassCache=true");
        ratingRes.EnsureSuccessStatusCode();
        var ratedP = await ratingRes.Content.ReadFromJsonAsync<PagedResult<MovieSummaryDto>>();
        Assert.NotNull(ratedP);
        Assert.Single(ratedP!.Items);
        Assert.Equal("cloud-whiskers-sky-express", ratedP.Items.First().Slug);

        var sortedRes = await client.GetAsync("/api/v1/movies?sortBy=title_asc&bypassCache=true");
        sortedRes.EnsureSuccessStatusCode();
        var sorted = await sortedRes.Content.ReadFromJsonAsync<PagedResult<MovieSummaryDto>>();
        Assert.NotNull(sorted);
        var titles = sorted!.Items.Select(m => m.Title).ToArray();
        Assert.Equal(titles.OrderBy(t => t, StringComparer.Ordinal).ToArray(), titles);

        var cursorRes = await client.GetAsync("/api/v1/movies/cursor?format=IMAX&pageSize=1&bypassCache=true");
        cursorRes.EnsureSuccessStatusCode();
        var cursorPage = await cursorRes.Content.ReadFromJsonAsync<CursorPagedResult<MovieSummaryDto>>();
        Assert.NotNull(cursorPage);
        Assert.Single(cursorPage!.Items);
        Assert.True(cursorPage.HasMore);
        Assert.NotNull(cursorPage.NextCursor);
    }

    [Fact]
    public async Task MovieDetailBySlug_AndLegacyIdRoute_BothWorkWithLazyTrailerAndShowtimeFilters()
    {
        using var client = _factory.CreateClient();

        var apiRes = await client.GetAsync("/api/v1/movies/by-slug/interstellar-horizon");
        apiRes.EnsureSuccessStatusCode();
        var movie = await apiRes.Content.ReadFromJsonAsync<MovieDetailDto>();
        Assert.NotNull(movie);
        Assert.Equal("IMAX", movie!.Format);
        Assert.False(string.IsNullOrWhiteSpace(movie.TrailerUrl));

        // New SEO slug route
        var slugPageRes = await client.GetAsync("/phim/interstellar-horizon");
        Assert.Equal(HttpStatusCode.OK, slugPageRes.StatusCode);
        var slugHtml = await slugPageRes.Content.ReadAsStringAsync();
        Assert.Contains("Interstellar Horizon", slugHtml);
        Assert.Contains("youtube-nocookie.com/embed/zSWdZVtXT7E", slugHtml);
        Assert.Contains("detailDateTabs", slugHtml);

        // Legacy ID route remains 100% compatible
        var legacyRes = await client.GetAsync($"/Movies/Details/{movie.Id}");
        Assert.Equal(HttpStatusCode.OK, legacyRes.StatusCode);
    }

    [Fact]
    public async Task CinemasPageAndApi_ReturnCinemasWithEmbeddedMapAndShowtimes()
    {
        using var client = _factory.CreateClient();

        var apiRes = await client.GetAsync("/api/v1/cinemas");
        apiRes.EnsureSuccessStatusCode();
        var cinemas = await apiRes.Content.ReadFromJsonAsync<CinemaListItemDto[]>();
        Assert.NotNull(cinemas);
        Assert.True(cinemas!.Length >= 2);

        var listPageRes = await client.GetAsync("/Cinemas");
        Assert.Equal(HttpStatusCode.OK, listPageRes.StatusCode);
        var listHtml = await listPageRes.Content.ReadAsStringAsync();
        Assert.Contains("Hệ thống rạp CineRush", listHtml);

        var firstCinema = cinemas[0];
        var detailPageRes = await client.GetAsync($"/Cinemas/Details/{firstCinema.Id}");
        Assert.Equal(HttpStatusCode.OK, detailPageRes.StatusCode);
        var detailHtml = await detailPageRes.Content.ReadAsStringAsync();
        Assert.Contains(firstCinema.Name, detailHtml);
        Assert.Contains("openstreetmap.org/export/embed.html", detailHtml);
    }
}
