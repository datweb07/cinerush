# CineRush - High-Concurrency Cinema Ticket Booking System (.NET 10 LTS)

[![CI/CD](https://img.shields.io/badge/CI%2FCD-GitHub%20Actions-2088FF?logo=githubactions&logoColor=white)](./.github/workflows/ci-cd.yml)
[![.NET 10 LTS](https://img.shields.io/badge/.NET-10.0%20LTS-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)](https://www.postgresql.org/)
[![Valkey / Redis](https://img.shields.io/badge/Valkey%20%2F%20Redis-Cache%20%26%20Backplane-DC382D?logo=redis&logoColor=white)](https://valkey.io/)
[![RabbitMQ](https://img.shields.io/badge/RabbitMQ-Async%20Queue%20%2B%20DLQ-FF6600?logo=rabbitmq&logoColor=white)](https://www.rabbitmq.com/)

**CineRush** is a production-styled, full-stack cinema ticket booking platform built with **ASP.NET Core (.NET 10 LTS)**, **Clean Architecture**, **PostgreSQL**, **Valkey/Redis**, **RabbitMQ**, **SignalR**, **TypeScript (`esbuild`)**, **OpenTelemetry / Prometheus / Grafana**, and **Testcontainers** - engineered to survive flash-sale concurrency spikes and **\$0 free-tier cloud constraints** (cold starts, connection poolers, ephemeral disks, and blocked SMTP ports).

- **Live Demo (Render Free):** `[TBD - paste your https://<app>.onrender.com URL here]` *(Note: Render Free sleeps after 15m of inactivity; first request may take ~45–60s to wake.)*
- **Swagger / OpenAPI:** `[TBD - https://<app>.onrender.com/swagger]`
- **Demo Accounts (Dev / Demo Seed):**
  - **Admin:** `admin@cinerush.local` / `Admin@123456`
  - **Staff:** `staff@cinerush.local` / `Staff@123456`
  - **Customer:** `customer@cinerush.local` / `Customer@123456`

---

## System Architecture

```mermaid
flowchart TB
    Browser["Browser (Razor MVC + Bootstrap 5 + TypeScript / esbuild)"] --> App
    Scanner["Staff QR Scanner (html5-qrcode)"] --> App
    K6["k6 Load Tests / REST Clients"] --> App

    subgraph App["CineRush.Web - Non-Root Multi-Stage Docker (.NET 10 LTS)"]
        MW["Serilog + CorrelationId + RateLimiter + Idempotency + Compression + OutputCache"]
        Endpoints["MVC Views + Versioned REST API (/api/v1) + SignalR Hubs"]
        Workers["In-Process BackgroundServices: RabbitMQ Consumer (Retry/DLQ) + SeatHoldSweeper"]
        Obs["/health/live, /health/ready, /metrics (OpenTelemetry Prometheus)"]
    end

    App --> PG[("PostgreSQL 16 (Supabase/Aiven)\nxmin, FTS + pg_trgm GIN, Keyset Index")]
    App --> Redis[("Valkey / Redis\nCache-Aside, Seat Lock, SignalR Backplane")]
    App --> RMQ[["RabbitMQ (CloudAMQP)\nFallback: In-Process Channel"]]
    App --> Cloud["Cloudinary CDN\nPosters & QR Ticket PNGs"]
    App --> Email["Resend / Brevo\nHTTP Email API (No SMTP)"]
    Obs --> Graf["Prometheus + Grafana / Grafana Cloud"]
```

- Detailed architecture & dependency rule: [docs/ARCHITECTURE.md](./docs/ARCHITECTURE.md)
- Entity Relationship Diagram (17 tables): [docs/ERD.md](./docs/ERD.md)

---

## Key Backend Engineering Highlights

| Area | Implementation |
| :--- | :--- |
| **Clean Architecture** | `Domain` (zero external deps, rich invariants) → `Application` (DTOs, FluentValidation, Ports) → `Infrastructure` (EF Core/Npgsql, Redis, RabbitMQ, Cloudinary, HTTP Email) → `Web` (MVC, API v1, SignalR, DI Root) |
| **Auth & Security** | Dual-scheme `PolicyScheme` (**HttpOnly Cookie** for MVC + **JWT Bearer** for API/SignalR), **Refresh Token Rotation** (SHA-256 hashed + **Reuse/Theft Detection**), **RBAC** (`Admin`, `Staff`, `Customer`), RFC 7807 `ProblemDetails` |
| **Zero Double-Booking** | 4 benchmarkable `ISeatHoldStrategy` implementations: **PostgreSQL `xmin` Optimistic Concurrency** (default), **`SELECT ... ORDER BY id FOR UPDATE`** (deadlock-free), **Unique Constraint (`23505`)**, and **Redis `SET NX PX` + Lua Atomic Unlock** |
| **Checkout Safety** | Scoped **`Idempotency-Key`** (`422` payload mismatch, `409` in-flight lock, `X-Idempotency-Replayed: true`), Built-in **Rate Limiter** (`429 ProblemDetails`), **HMAC-SHA256** Mock Payment Webhook |
| **Realtime & Cold Start** | **SignalR + Redis Backplane** (`/hubs/seats`, `/hubs/notifications`), modular **TypeScript + esbuild** client, **8-min TTL** with **lazy expiry** + cold-start `SeatHoldSweeperHostedService` |
| **Caching, Search & DB** | **Redis Cache-Aside** (per-key `SemaphoreSlim` stampede protection, TTL jitter, O(1) namespace version invalidation), **PostgreSQL generated `tsvector` + `pg_trgm` GIN**, **Keyset Pagination**, **Compiled Queries**, **Output Cache + Brotli/Gzip** |
| **Async Queue & Media** | **RabbitMQ** durable exchange/DLX/DLQ, exponential retry, **Idempotent Consumer** (`processed_messages`), `System.Threading.Channels` fallback, **`QRCoder` PNG -> Cloudinary**, **Resend/Brevo HTTP Email API** |
| **Admin, Staff & Ops** | Admin CRUD + **Cloudinary poster upload** + **Visual Seat Layout Designer** + **Chart.js Revenue/Occupancy Dashboard** + Mock Refund; **Staff `html5-qrcode` Scanner**; live **System/Performance Monitor** |
| **Observability & CI/CD** | **Serilog + `X-Correlation-ID`**, **OpenTelemetry**, **Prometheus `/metrics`**, pre-provisioned **Grafana Dashboard**, **21+ Testcontainers Integration Tests** (Postgres + Valkey + RabbitMQ), **GitHub Actions CI/CD** |

---

## Metrics Ledger (Measured Benchmark Evidence)

> **Honesty Rule:** Every metric below is reserved for **real measurements** executed via `/loadtests` and `docs/sql/benchmark-db-queries.sql`. Full methodology and reproducible commands live in [docs/PERFORMANCE.md](./docs/PERFORMANCE.md).

| # | Optimization / Safeguard | Metric | Before | After | Improvement |
| :-: | :--- | :--- | :---: | :---: | :---: |
| 1 | Double-booking prevention (500–1000 VUs, 4 strategies) | Double bookings / p95 | `[TBD]` | `[TBD]` | **0 double-bookings** |
| 2 | Redis Cache-Aside + Stampede Protection | p95 / RPS / Hit Rate | `[TBD]` | `[TBD]` | `[TBD]` |
| 3 | RabbitMQ Async post-checkout (QR + Email) | Checkout p95 / p99 | `[TBD]` | `[TBD]` | `[TBD]` |
| 4 | Search (>= 100k movies): `ILIKE` vs FTS/`pg_trgm` vs ES | Query p95 | `[TBD]` | `[TBD]` | `[TBD]` |
| 5 | DB Optimization: Deep `OFFSET` vs Keyset Cursor | `EXPLAIN ANALYZE` / p95 | `[TBD]` | `[TBD]` | `[TBD]` |
| 6 | SignalR + Redis Backplane (2 instances behind Nginx) | Broadcast p95 / Conns | `[TBD]` | `[TBD]` | `[TBD]` |
| 7 | Idempotency Key (10x retries) & Rate Limiter | Duplicate orders / 429 | `[TBD]` | `[TBD]` | **0 duplicate orders** |
| 8 | Output Caching & Brotli/Gzip Compression | Payload bytes / TTFB | `[TBD]` | `[TBD]` | `[TBD]` |

---

## Quick Start (Local Docker Compose)

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js 22+](https://nodejs.org/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- *(Optional for benchmarks)* [k6](https://k6.io/)

### Run Locally
```powershell
# 1. Start PostgreSQL 16, Valkey 8, and RabbitMQ 4
docker compose up -d

# 2. Build TypeScript frontend bundles (SignalR seat map, notifications, QR scanner)
cd src/CineRush.Web
npm ci
npm run typecheck
npm run build
cd ../..

# 3. Run Unit Tests & Testcontainers Integration Tests (Postgres + Valkey + RabbitMQ)
dotnet test tests/CineRush.UnitTests
dotnet test tests/CineRush.IntegrationTests

# 4. Run CineRush Web (auto-applies EF Core migrations & dev seed data)
dotnet run --project src/CineRush.Web
```

### Run Local Observability Stack (Prometheus + Grafana + Optional Elasticsearch)
```powershell
# Prometheus (http://localhost:9090) & Grafana (http://localhost:3000, admin/admin)
docker compose -f docker-compose.observability.yml up -d

# Optional: include local Elasticsearch 8 (http://localhost:9200) for Benchmark #4
docker compose -f docker-compose.observability.yml --profile bench up -d
```

### Run 2-Instance Scale-Out Cluster (SignalR + Redis Backplane Benchmark #6)
```powershell
docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --build
# Access load-balanced cluster at http://localhost:8088
```

---

## Architecture Decision Records (ADRs)

- [ADR-001: Modular Monolith, PostgreSQL Concurrency Model & Cloudinary Storage](./docs/adr/001-architecture-and-storage.md)
- [ADR-002: Dual-Scheme Auth (Cookie + JWT), Refresh Token Rotation & Unified ProblemDetails](./docs/adr/002-auth-cookie-jwt-rotation.md)
- [ADR-003: 4 Double-Booking Lock Strategies, Idempotency Key & Rate Limiting](./docs/adr/003-double-booking-and-idempotency.md)
- [ADR-004: SignalR + Valkey/Redis Backplane & Cold-Start Seat Hold Sweeper](./docs/adr/004-signalr-redis-backplane-and-cold-start-sweeper.md)
- [ADR-005: Redis Cache-Aside (Stampede Protection), Postgres FTS+pg_trgm vs Elasticsearch & Keyset Pagination](./docs/adr/005-caching-fts-and-db-optimization.md)
- [ADR-006: RabbitMQ In-Process Consumer, Retry/DLQ, Idempotency & HTTP Email API](./docs/adr/006-rabbitmq-inprocess-consumer-and-http-email.md)
- [ADR-007: Non-Root Multi-Stage Docker, Reverse Proxy Headers & \$0 Free-Tier Deployment](./docs/adr/007-free-tier-deployment-and-ci-cd.md)
- [ADR-008: Observability Stack (Serilog + OTel + Prometheus/Grafana) & Local ES Benchmark](./docs/adr/008-observability-and-elasticsearch-tradeoff.md)
- [ADR-009: Secondary Enterprise Cloud Proof via Azure Bicep (Container Apps + PostgreSQL)](./docs/adr/009-cloud-proof-azure-bicep.md)

## Additional Docs & Screenshots

- Free-tier deployment guide (Render + Supabase/Aiven + CloudAMQP + Cloudinary + Resend/Brevo): [docs/DEPLOY_FREE.md](./docs/DEPLOY_FREE.md)
- Enterprise Cloud Proof with Azure Bicep IaC (Deploy & Teardown): [docs/CLOUD_PROOF_AZURE.md](./docs/CLOUD_PROOF_AZURE.md) | [deploy/azure/main.bicep](./deploy/azure/main.bicep)
- CV Bullets & 20 Backend Interview Q&As: [docs/INTERVIEW_QA.md](./docs/INTERVIEW_QA.md)
- **Screenshots:** `[TBD - add screenshots of Realtime Seat Map, Admin Chart.js Dashboard, Staff QR Scanner, System/Performance Monitor, Grafana Dashboard, and GitHub Actions CI]`
