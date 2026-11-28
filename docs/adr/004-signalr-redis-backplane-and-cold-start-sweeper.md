# ADR-004: SignalR + Valkey/Redis Backplane & Cold-Start-Resilient Seat Hold Sweeper

- **Status:** Accepted
- **Date:** 2026-11-28
- **Phase:** Phase 4 — Realtime Seat Map, TypeScript Frontend & Hold Sweeper

## Context

Users viewing the same showtime must see seat status transitions (`Available` -> `Held` -> `Sold` / `Available`) in realtime without reloading the page. At the same time, Render Free sleeps after 15 minutes of inactivity and free-tier Redis/Valkey is non-durable.

## Decisions

### 1. SignalR (Not WebRTC) with Redis/Valkey Backplane
- **Why SignalR over WebRTC:** Seat map updates and booking confirmations are server-to-client fan-out broadcasts (1-to-many per showtime group), not peer-to-peer media streams. WebRTC adds STUN/TURN infrastructure and NAT traversal complexity with zero benefit here.
- **Why Redis/Valkey Backplane:** When scaling horizontally to 2+ instances behind a load balancer (`docker-compose.scale.yml` + Nginx `ip_hash` sticky sessions), a user connected to `web-1` must receive `SeatsUpdated` triggered by a checkout hitting `web-2`. `AddStackExchangeRedis` propagates group broadcasts across all instances via Redis Pub/Sub.
- **Graceful Degradation:** `AbortOnConnectFail = false` ensures single-instance mode still runs cleanly if Redis is omitted during local dev.

### 2. Dual-Layer Expiration: Lazy Expiry Check + Periodic Cold-Start Sweeper
- **Lazy Check:** Every seat read (`GetEffectiveStatus(utcNow)`) and write (`ShowtimeSeat.Hold`) treats `Status == Held && HoldExpiresAt <= utcNow` as immediately available. Even if Render slept for 15 minutes and missed background sweeps, no seat is ever stuck.
- **Periodic Sweeper (`SeatHoldSweeperHostedService`):** Runs an initial catch-up sweep 2 seconds after startup/wake-up and every 15 seconds thereafter in bounded batches of 200 rows, releasing expired holds, expiring overdue `Pending` bookings, purging stale `active_seat_holds` / `idempotency_records`, and broadcasting `SeatsUpdated(Available)` via SignalR so open browsers unlock seats immediately.

### 3. Modular TypeScript Bundled with `esbuild`
- Interactive client code (`wwwroot/ts/`) is strictly typed with TypeScript (`tsc --noEmit`) and bundled into `wwwroot/js/dist/` with `esbuild` (including `@microsoft/signalr`), removing inline `<script>` sprawl and avoiding runtime CDN dependencies.
