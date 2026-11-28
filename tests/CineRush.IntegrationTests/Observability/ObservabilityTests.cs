using System.Net;
using CineRush.IntegrationTests.Infrastructure;

namespace CineRush.IntegrationTests.Observability;

public sealed class ObservabilityTests : IClassFixture<CineRushWebFactory>
{
    private readonly CineRushWebFactory _factory;

    public ObservabilityTests(CineRushWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CorrelationIdMiddleware_EchoesIncomingHeaderAndGeneratesWhenMissing()
    {
        using var client = _factory.CreateClient();

        // 1. Incoming X-Correlation-ID is preserved
        using var req = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        req.Headers.Add("X-Correlation-ID", "test-corr-12345");
        var res1 = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        Assert.Equal("test-corr-12345", res1.Headers.GetValues("X-Correlation-ID").Single());

        // 2. Missing X-Correlation-ID generates a non-empty ID
        var res2 = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var generated = res2.Headers.GetValues("X-Correlation-ID").Single();
        Assert.False(string.IsNullOrWhiteSpace(generated));
    }

    [Fact]
    public async Task PrometheusMetricsEndpoint_ExposesCustomCineRushMetrics()
    {
        using var client = _factory.CreateClient();

        // Warm one catalog request so cache gauges have data
        _ = await client.GetAsync("/api/v1/movies");

        var metricsRes = await client.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, metricsRes.StatusCode);

        var body = await metricsRes.Content.ReadAsStringAsync();
        Assert.Contains("cinerush_cache_hits_total", body);
        Assert.Contains("cinerush_queue_processed_total", body);
        Assert.Contains("cinerush_signalr_active_connections", body);
    }
}
