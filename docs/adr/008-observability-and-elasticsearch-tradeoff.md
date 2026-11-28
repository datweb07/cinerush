# ADR-008: Observability Stack (Serilog + OpenTelemetry + Prometheus/Grafana) & Local-Only Elasticsearch Benchmarking

- **Status:** Accepted
- **Date:** 2026-11-28
- **Phase:** Phase 9 — Observability & Performance Validation

## Context

In production and under load testing, engineers need end-to-end request correlation across HTTP, EF Core, Redis, SignalR, and RabbitMQ, plus real-time visibility into latency percentiles (p95/p99), cache hit rates, queue/DLQ depths, and .NET runtime memory/GC — all without exceeding \$0 free-tier RAM limits.

## Decisions

### 1. Structured Logging (Serilog) + `X-Correlation-ID` Propagation
- `CorrelationIdMiddleware` preserves client-supplied `X-Correlation-ID` (or generates a 32-hex ID), sets `HttpContext.TraceIdentifier` (linking straight into `ProblemDetails.traceId`), echoes the header on responses, and pushes `CorrelationId` into Serilog `LogContext`.

### 2. OpenTelemetry + Prometheus `/metrics` + Optional OTLP (Grafana Cloud Free)
- `CineRushMetrics` registers a custom `Meter("CineRush.Metrics")` exporting live `ObservableGauge` metrics (`cinerush_cache_hit_rate_percent`, `cinerush_queue_main_depth`, `cinerush_queue_dlq_depth`, `cinerush_signalr_active_connections`) alongside ASP.NET Core HTTP duration histograms and .NET runtime GC/CPU metrics at `/metrics`.
- Locally, `docker-compose.observability.yml` runs Prometheus + pre-provisioned Grafana (`http://localhost:3000`); in production, setting `Observability__OtlpEndpoint` forwards traces & metrics to **Grafana Cloud Free** (always verify current free-tier series/retention limits on grafana.com).

### 3. Local-Only Elasticsearch (`--profile bench`) for Empirical Comparison
- Elasticsearch requires >= 512MB–1GB JVM heap alone and an extra synchronization pipeline, making it impractical for \$0 free-tier hosting.
- We include a lightweight single-node Elasticsearch container under `docker-compose.observability.yml --profile bench` and `/api/v1/benchmark/elasticsearch/*` endpoints purely to measure real p95 latency against PostgreSQL FTS + `pg_trgm` on >= 100k movies and document the exact engineering trade-off.
