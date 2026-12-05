# ADR-011: Admin Operations Suite, DLQ Peek/Replay, Shared Staff POS & Cold-Start Maintenance

- **Status:** Accepted
- **Date:** 2026-12-05

## Context
Real cinema operations require both back-office tooling (bulk showtimes with dynamic pricing rules, CSV exports, user lock/role management, CMS/FAQ/contact inbox, review moderation, dynamic settings, audit logs, DLQ inspection/replay) and front-of-house staff tooling (upgraded QR check-in + counter POS ticket sales) without exceeding Render Free's 512MB RAM / ephemeral filesystem limits.

## Decisions
1. **Separated `IAdminOperationsService`, `ICmsAndSettingsService`, and `IAuditLogService`**: Kept `IAdminManagementService` untouched for backwards compatibility while layering P0/P1 admin workflows and non-blocking `audit_logs` on top.
2. **Shared Booking Pipeline for Staff Counter POS**: `StaffOperationsService.CreateCounterPosSaleAsync` delegates directly to `IBookingService` (`HoldSeatsAsync` → `CreateBookingAsync` → `CompleteMockPaymentAsync(processSynchronously: true)`). Counter sales automatically inherit double-booking protection, SignalR live seat updates, and instant QR ticket generation.
3. **Non-Destructive DLQ Peek & Replay (`IDlqManagementService`)**: Peeks `cinerush.booking.confirmed.dlq` using `autoAck: false` followed by `BasicNack(requeue: true)`; replays messages to `cinerush.events` with `x-retry-count = 0` and `BasicAck`.
4. **Single Cold-Start-Safe Maintenance Worker (`CinemaMaintenanceHostedService`)**: Consolidates `ComingSoon → NowShowing` transitions, 2-hour showtime reminders (deduplicated against `notifications`), token/idempotency cleanup, and loyalty backfill into one lightweight 10-minute `BackgroundService`.
5. **Config-Gated Rich Catalog Seed**: `Database:SeedRichCatalog` (default `false`) seeds 32 realistic movies for live demos while keeping deterministic 5-movie assertions intact in automated tests.

## Consequences
- Online and counter POS ticket sales cannot double-book the same seat.
- All operational maintenance survives Render Free sleep/cold starts idempotently.
