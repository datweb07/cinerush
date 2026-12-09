# ADR-007: Non-Root Multi-Stage Docker Container, Reverse Proxy Headers & Free-Tier Deployment Topology

- **Status:** Accepted
- **Date:** 2026-11-28
- **Phase:** Phase 8 - Docker, CI/CD & Free-Tier Cloud Deployment

## Context

Deploying a .NET 10 + TypeScript + PostgreSQL + Redis + RabbitMQ application at **\$0/month** requires strict adherence to free-tier constraints: ephemeral container filesystems, dynamic `$PORT` assignment, TLS termination at edge proxy, outbound SMTP blocking, 15-minute idle sleep, and small database connection pools.

## Decisions

### 1. Three-Stage Non-Root `Dockerfile` (Node 22 -> .NET 10 SDK -> .NET 10 ASP.NET Runtime)
- Stage 1 (`node:22-alpine`) runs `npm ci && npm run typecheck && npm run build` so production containers never ship `node_modules`, TypeScript compiler, or raw sources.
- Stage 2 restores `.csproj` layers first for fast CI rebuilds, then publishes framework-dependent binaries (`/p:UseAppHost=false`).
- Stage 3 runs strictly as non-root `USER $APP_UID` (verified automatically by GitHub Actions CI `test "$USER_ID" != "0"`!) and launches via `exec dotnet CineRush.Web.dll` bound to `http://+:${PORT:-8080}` so PID 1 handles `SIGTERM` cleanly.

### 2. Reverse Proxy Readiness (`UseForwardedHeaders` + Configurable `HttpsRedirection`)
- Render terminates HTTPS at its load balancer and proxies HTTP to the container. Enabling `ForwardedHeaders` (`X-Forwarded-For`, `X-Forwarded-Proto`) ensures real client IPs reach the Rate Limiter and `Request.Scheme` reflects HTTPS, while `HttpsRedirection__Enabled=false` prevents 307 redirect loops.

### 3. External Free PostgreSQL (Supabase / Aiven) Over Render Free Postgres
- Render Free PostgreSQL expires after 30 days. Supabase/Aiven Free PostgreSQL avoids forced 30-day data loss; connection strings explicitly disable Npgsql auto-prepare (`Max Auto Prepare=0;No Reset On Close=true`) for compatibility with Supavisor/PgBouncer transaction poolers and cap pool size (`Maximum Pool Size=10`).

### 4. Automated CI Gate Before Deploy
- GitHub Actions runs TypeScript typecheck/build, xUnit Unit Tests, full Testcontainers Integration Tests (PostgreSQL + Valkey + RabbitMQ), and Docker non-root verification on every PR and push to `main` before triggering the Render Deploy Hook.
