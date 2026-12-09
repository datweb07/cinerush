using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CineRush.Application.Bookings.DTOs;
using CineRush.Application.Common.Interfaces;
using CineRush.Infrastructure.Persistence;
using CineRush.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CineRush.IntegrationTests.Bookings;

public sealed class RoomLayoutEndpointTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public RoomLayoutEndpointTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetRoomLayout_ReturnsStaticGeometryWithETag_304NotModified_AndRedisCacheHit()
    {
        Guid showtimeId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CineRushDbContext>();
            showtimeId = await db.Showtimes.AsNoTracking().Select(s => s.Id).FirstAsync();
        }

        using var client = _factory.CreateClient();

        // 1. First request returns 200 OK with static 3D geometry + ETag + no live availability fields
        var res1 = await client.GetAsync($"/api/v1/showtimes/{showtimeId}/room-layout");
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        Assert.NotNull(res1.Headers.ETag);

        var rawJson = await res1.Content.ReadAsStringAsync();
        Assert.DoesNotContain("heldByUserId", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("effectiveStatus", rawJson, StringComparison.OrdinalIgnoreCase);

        var layout = await res1.Content.ReadFromJsonAsync<RoomLayoutDto>();
        Assert.NotNull(layout);
        Assert.Equal(showtimeId, layout!.ShowtimeId);
        Assert.True(layout.Screen.WidthM >= 3.0);
        Assert.True(layout.Screen.HeightM >= 1.8);
        Assert.Equal(48, layout.Seats.Count);

        // 2. Conditional GET with matching If-None-Match returns 304 Not Modified
        using var condReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/showtimes/{showtimeId}/room-layout");
        condReq.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(res1.Headers.ETag!.Tag));
        var res304 = await client.SendAsync(condReq);
        Assert.Equal(HttpStatusCode.NotModified, res304.StatusCode);

        // 3. Verify Redis cache-aside hit via IRoomLayoutService directly
        using (var scope = _factory.Services.CreateScope())
        {
            var cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
            var svc = scope.ServiceProvider.GetRequiredService<IRoomLayoutService>();
            var beforeHits = cache.GetStats().Hits;
            _ = await svc.GetShowtimeRoomLayoutAsync(showtimeId);
            var afterHits = cache.GetStats().Hits;
            Assert.True(afterHits > beforeHits, $"Expected room-layout Redis cache hit (before={beforeHits}, after={afterHits}).");
        }
    }
}
