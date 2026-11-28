using System.Diagnostics.Metrics;
using CineRush.Application.Bookings.Interfaces;
using CineRush.Application.Common.Interfaces;

namespace CineRush.Web.Infrastructure;

/// <summary>
/// Exports CineRush domain/runtime telemetry (cache hit rate, queue depths, SignalR connections)
/// to OpenTelemetry &amp; Prometheus (/metrics).
/// </summary>
public sealed class CineRushMetrics : IDisposable
{
    public const string MeterName = "CineRush.Metrics";

    private readonly Meter _meter = new(MeterName, "1.0.0");

    public CineRushMetrics(
        ICacheService cacheService,
        IQueueMetricsTracker queueMetrics,
        ISignalRConnectionTracker signalRTracker)
    {
        _meter.CreateObservableGauge(
            "cinerush_cache_hits_total",
            () => cacheService.GetStats().Hits,
            description: "Total Redis cache-aside hits");

        _meter.CreateObservableGauge(
            "cinerush_cache_misses_total",
            () => cacheService.GetStats().Misses,
            description: "Total Redis cache-aside misses");

        _meter.CreateObservableGauge(
            "cinerush_cache_hit_rate_percent",
            () => cacheService.GetStats().HitRatePercent,
            unit: "%",
            description: "Current Redis cache-aside hit rate percentage");

        _meter.CreateObservableGauge(
            "cinerush_cache_stampede_coalesced_total",
            () => cacheService.GetStats().StampedeCoalesced,
            description: "Concurrent requests coalesced by single-flight stampede protection");

        _meter.CreateObservableGauge(
            "cinerush_queue_main_depth",
            () => queueMetrics.GetSnapshot().MainQueueDepth,
            description: "Current depth of RabbitMQ main booking queue");

        _meter.CreateObservableGauge(
            "cinerush_queue_dlq_depth",
            () => queueMetrics.GetSnapshot().DeadLetterQueueDepth,
            description: "Current depth of RabbitMQ dead-letter queue");

        _meter.CreateObservableGauge(
            "cinerush_queue_processed_total",
            () => queueMetrics.GetSnapshot().MessagesProcessed,
            description: "Total booking confirmation messages processed");

        _meter.CreateObservableGauge(
            "cinerush_queue_retries_total",
            () => queueMetrics.GetSnapshot().RetriesAttempted,
            description: "Total consumer retries attempted");

        _meter.CreateObservableGauge(
            "cinerush_queue_deadlettered_total",
            () => queueMetrics.GetSnapshot().DeadLetteredCount,
            description: "Total messages routed to dead-letter queue");

        _meter.CreateObservableGauge(
            "cinerush_signalr_active_connections",
            () => new[]
            {
                new Measurement<int>(signalRTracker.ActiveSeatHubConnections, new KeyValuePair<string, object?>("hub", "SeatHub")),
                new Measurement<int>(signalRTracker.ActiveNotificationHubConnections, new KeyValuePair<string, object?>("hub", "NotificationHub"))
            },
            description: "Active SignalR connections by hub");
    }

    public void Dispose() => _meter.Dispose();
}
