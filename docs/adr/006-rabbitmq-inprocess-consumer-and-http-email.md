# ADR-006: RabbitMQ In-Process Consumer (`BackgroundService`), Retry/DLQ, Idempotent Processing & HTTP Email API

- **Status:** Accepted
- **Date:** 2026-11-28
- **Phase:** Phase 6 - Asynchronous Post-Checkout Pipeline

## Context

After payment succeeds, CineRush must generate PNG QR codes for every ticket, upload them to **Cloudinary**, send a confirmation email, and notify the customer in realtime. Running these I/O-heavy steps synchronously inside `POST /api/v1/payments/mock/complete` inflates checkout p95/p99 latency and couples payment confirmation to external third-party availability (Cloudinary, Resend/Brevo).

Additionally, Render Free imposes two hard constraints:
1. No free standalone background worker service (only free Web Service).
2. Outbound SMTP ports (25, 465, 587) are blocked.

## Decisions

### 1. In-Process RabbitMQ Consumer (`BackgroundService`) + `System.Threading.Channels` Fallback
- We host `BookingConfirmedConsumerHostedService` inside `CineRush.Web` rather than deploying a separate paid worker dyno.
- **Trade-off:** Background CPU/RAM shares the 512MB Render Free web container and scales 1:1 with web instances (mitigated by bounded `PrefetchCount = 5` and lightweight PNG/HTTP work). Because the consumer logic is cleanly encapsulated in `IBookingPostConfirmationProcessor`, extracting it into a dedicated worker host later requires zero business-logic changes.
- **Dev Fallback:** When `RabbitMQ:ConnectionString` is omitted (or broker is temporarily unreachable on publish), events route through a bounded `System.Threading.Channels` queue with the same retry and idempotency guarantees.

### 2. Durable Topology, Exponential Retry, Dead-Letter Queue (DLQ) & Cold-Start Recovery
- Exchange `cinerush.events` -> durable queue `cinerush.booking.confirmed` with `x-dead-letter-exchange = cinerush.dlx` -> durable DLQ `cinerush.booking.confirmed.dlq`.
- Transient failures retry up to `MaxRetries = 3` via `x-retry-count` header with exponential backoff; exhausted poison messages are rejected via `BasicNack(requeue: false)` and routed to DLQ for operator inspection.
- **Cold-Start Recovery:** Messages are published with `Persistent = true` and manually ACKed only after processing succeeds. If Render sleeps/restarts mid-flight, RabbitMQ redelivers unacked messages on reconnect.

### 3. Idempotent Consumer via `processed_messages`
- At-least-once broker delivery becomes **effectively-once** by persisting `MessageId` in `processed_messages (message_id PK)` inside the same PostgreSQL transaction as attaching ticket QR URLs, catching SQLSTATE `23505` on concurrent redeliveries.

### 4. Email via HTTP API (Resend / Brevo) & Managed QR (`QRCoder` + Cloudinary)
- `HttpEmailService` sends transactional email over HTTPS (`api.resend.com` / `api.brevo.com`), bypassing Render's SMTP port block cleanly, with `LogOnly` mode for local dev/tests.
- `PngQrCodeGenerator` (`QRCoder` `PngByteQRCode`) avoids native `libgdiplus` issues on Linux Docker containers, uploading PNG streams via `IImageStorageService` to **Cloudinary** (with inline base64 fallback when credentials are omitted locally).
