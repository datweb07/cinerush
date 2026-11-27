# ADR-001: Modular Monolith (Clean Architecture), PostgreSQL Concurrency Model & Cloudinary Storage

- **Status:** Accepted
- **Date:** 2026-11-27
- **Phase:** Phase 1 — Foundation & Domain

## Context

CineRush is a high-concurrency cinema ticket booking system built on **ASP.NET Core (.NET 10 LTS)** with a strict **\$0 free-tier infrastructure constraint** (Render Free Web Service, Supabase/Aiven PostgreSQL, Aiven Valkey/Render Key Value, CloudAMQP, Cloudinary, Resend/Brevo).

Three foundational decisions must be locked in before writing feature code:
1. Service topology (Monolith vs Microservices)
2. Seat state & hold-expiry persistence model (under Render Free 15-minute sleep / cold-start)
3. Media storage for movie posters and QR ticket images

## Decisions

### 1. Modular Monolith with Clean Architecture (`Domain` / `Application` / `Infrastructure` / `Web`)
- Keep all layers in one deployable Docker container (`CineRush.Web`) with strict inward dependencies (`Application` does not depend on EF Core, Npgsql, Redis, RabbitMQ, or Cloudinary).
- **Trade-off:** We give up independent horizontal scaling of background consumers on the free tier, in exchange for zero extra hosting cost, simpler transactions, lower latency, and clean module boundaries that allow extracting a standalone worker later without changing domain/application code.

### 2. Separate `seats` (Physical Layout) and `showtime_seats` (Per-Showtime Allocation)
- `showtime_seats` enforces `UNIQUE(showtime_id, seat_id)` at the database level and maps PostgreSQL's built-in `xmin` system column (`RowVersion`) as an EF Core optimistic concurrency token.
- Hold expiration is stored durably in `hold_expires_at` (`timestamptz`) and evaluated lazily on reads (`IsEffectivelyAvailable(utcNow)`) in addition to periodic sweeping.
- **Trade-off:** Slight extra write/index cost per showtime compared to Redis-only holds, in exchange for **zero data loss on Redis eviction** and **full resilience to Render cold starts**.

### 3. Cloudinary for Posters & QR Images (behind `IImageStorageService`)
- Render Free uses an ephemeral filesystem that resets on every redeploy or container restart.
- We abstract media upload/deletion via `IImageStorageService` in `CineRush.Application` and store both `Url` and `PublicId` (`poster_public_id`, `qr_image_public_id`) so images can be cleanly replaced or removed on **Cloudinary** (free CDN + on-the-fly image optimization).
- **Trade-off:** Adds an external SaaS dependency, mitigated by the port/adapter interface so local dev or another provider can be swapped via DI without touching domain logic.
