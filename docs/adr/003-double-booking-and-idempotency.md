# ADR-003: Double-Booking Concurrency Strategies, Idempotency Keys & Rate Limiting

- **Status:** Accepted
- **Date:** 2026-11-28
- **Phase:** Phase 3 - Core Booking Flow & High-Concurrency Safeguards

## Context

During peak cinema releases ("Flash Sale" seat rush), 500–1000 concurrent requests can target the same seat simultaneously, and flaky mobile networks frequently retry checkout/payment POST requests. We must guarantee **0 double-bookings** and **0 duplicate orders** while remaining resilient to Render Free cold starts and volatile free-tier Redis instances.

## Decisions

### 1. Strategy Pattern for 4 Double-Booking Mechanisms (Default: Optimistic Concurrency `xmin`)
All 4 strategies implement `ISeatHoldStrategy` and can be toggled via config or `X-Lock-Strategy` header for repeatable k6 benchmarks:

| Strategy | Mechanism | Pros | Trade-offs |
| :--- | :--- | :--- | :--- |
| **`OptimisticConcurrency` (Default)** | PostgreSQL `xmin` system column (`RowVersion`), fails fast with `DbUpdateConcurrencyException` -> `409 Conflict` | No long-held DB locks, high throughput, zero extra lock table | Losers incur wasted read + rolled-back update under extreme hot-row contention |
| **`PessimisticLock`** | `SELECT ... WHERE id = ANY(...) ORDER BY id FOR UPDATE` inside transaction | Serializes hot rows cleanly; deterministic `ORDER BY id` prevents multi-seat deadlocks | Holds DB row locks + connections during contention; can exhaust small free-tier connection pools |
| **`UniqueConstraint`** | Insert into `active_seat_holds(showtime_seat_id PK)` catching PostgreSQL SQLSTATE `23505` | Enforced unconditionally by B-Tree unique index | Extra table write + expired-row cleanup overhead |
| **`RedisDistributedLock`** | Sorted `SET lock:seat:{id} {token} NX PX 5000` + atomic Lua compare-and-delete release, backed by PostgreSQL state | Shields PostgreSQL from hot-row contention spikes | Adds Redis round-trip & failure mode; Redis free tier is non-durable so PostgreSQL remains source of truth |

### 2. Scoped `Idempotency-Key` Filter on Checkout & Mock Payment
- Keys are scoped per user (`{userId}:{key}`) in `idempotency_records`.
- Payload SHA-256 hash is compared on replay; mismatched payloads return **`422 Unprocessable Entity`** (`IDEMPOTENCY_PAYLOAD_MISMATCH`).
- Concurrent identical retries are serialized by inserting an in-flight sentinel row (`ResponseStatus = 0`); losing retries wait briefly to replay or receive **`409 Conflict`** (`IDEMPOTENCY_IN_PROGRESS`).
- Replayed responses include `X-Idempotency-Replayed: true`.

### 3. Built-in ASP.NET Core Rate Limiter
- Partitioned per authenticated `userId` (or client IP for anonymous routes) across 3 policies: `api-global` (sliding window), `booking-write` (fixed window), and `auth-strict` (brute-force protection), rejecting with RFC 7807 `429 ProblemDetails` + `Retry-After`.
