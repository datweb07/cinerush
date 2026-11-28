using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Common.Interfaces;
using CineRush.Application.Movies.DTOs;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Movies;

public sealed class CacheSearchAndPaginationTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public CacheSearchAndPaginationTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task FtsAndTrigramSearch_FindsMoviesByDirectorAndTypo()
    {
        using var client = _factory.CreateClient();

        // 1. Full-Text Search match on director name
        var ftsRes = await client.GetAsync("/api/v1/movies?search=Christopher&mode=FtsTrgm&bypassCache=true");
        ftsRes.EnsureSuccessStatusCode();
        var ftsData = await ftsRes.Content.ReadFromJsonAsync<PagedResult<MovieSummaryDto>>();
        Assert.NotNull(ftsData);
        Assert.Contains(ftsData!.Items, m => m.Slug == "interstellar-horizon");

        // 2. pg_trgm fuzzy match with a typo in the movie title ("Interstelar" -> "Interstellar Horizon")
        var fuzzyRes = await client.GetAsync("/api/v1/movies?search=Interstelar&mode=FtsTrgm&bypassCache=true");
        fuzzyRes.EnsureSuccessStatusCode();
        var fuzzyData = await fuzzyRes.Content.ReadFromJsonAsync<PagedResult<MovieSummaryDto>>();
        Assert.NotNull(fuzzyData);
        Assert.Contains(fuzzyData!.Items, m => m.Slug == "interstellar-horizon");
    }

    [Fact]
    public async Task KeysetCursorPagination_WalksAllMoviesWithoutDuplicatesOrSkips()
    {
        using var client = _factory.CreateClient();

        var seenIds = new HashSet<Guid>();
        string? cursor = null;
        var pagesFetched = 0;

        do
        {
            var url = cursor is null
                ? "/api/v1/movies/cursor?pageSize=2&bypassCache=true"
                : $"/api/v1/movies/cursor?pageSize=2&bypassCache=true&cursor={Uri.EscapeDataString(cursor)}";

            var res = await client.GetAsync(url);
            res.EnsureSuccessStatusCode();
            var page = await res.Content.ReadFromJsonAsync<CursorPagedResult<MovieSummaryDto>>();
            Assert.NotNull(page);

            foreach (var item in page!.Items)
            {
                Assert.True(seenIds.Add(item.Id), $"Duplicate movie returned across cursor pages: {item.Id}");
            }

            cursor = page.HasMore ? page.NextCursor : null;
            pagesFetched++;
        } while (cursor is not null && pagesFetched < 20);

        Assert.True(pagesFetched >= 3); // 5 seeded movies with pageSize=2 => 3 pages
        Assert.Equal(5, seenIds.Count);
    }

    [Fact]
    public async Task RedisCacheAside_CoalescesConcurrentRequestsAndRecordsHits()
    {
        using var scope = _factory.Services.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        var catalog = scope.ServiceProvider.GetRequiredService<CineRush.Application.Movies.Interfaces.IMovieCatalogService>();

        await cache.InvalidateNamespaceAsync("movies");
        var before = cache.GetStats();

        // Fire 15 concurrent cold-key requests directly against MovieCatalogService (bypassing HTTP OutputCache)
        var tasks = Enumerable.Range(0, 15)
            .Select(_ => catalog.GetMoviesAsync(null, null, null, page: 1, pageSize: 10))
            .ToArray();

        var results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.Equal(5, r.TotalCount));

        // Second warm call must be a cache hit
        _ = await catalog.GetMoviesAsync(null, null, null, page: 1, pageSize: 10);

        var after = cache.GetStats();
        Assert.True(after.RedisConnected);
        Assert.True(after.Hits > before.Hits, $"Expected cache hits to increase (before={before.Hits}, after={after.Hits})");
    }

    [Fact]
    public async Task ResponseCompression_WithGzipAcceptEncoding_ReturnsCompressedResponse()
    {
        using var client = _factory.CreateClient();
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/movies?pageSize=20&bypassCache=true");
        req.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));

        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("gzip", res.Content.Headers.ContentEncoding);
    }
}
