# ADR-010: Productization, Booking Wizard, Loyalty Concurrency & Payment Gateway Abstraction

- **Status:** Accepted
- **Date:** 2026-12-05

## Context
CineRush originally showcased high-concurrency backend patterns (4 seat-hold strategies, RabbitMQ, SignalR, Redis cache-aside) with a developer-facing UI. To transform CineRush into a realistic production cinema platform (CGV/Lotte/Galaxy caliber) while preserving 100% of backend guarantees and $0 free-tier hosting constraints:
1. Public UI must never expose technical internals (`xmin`, `SELECT FOR UPDATE`, lock-strategy toggles, benchmark headers).
2. Ticket checkout must support multi-step state (Seats → F&B Combos → Voucher → Payment Method → E-Ticket Confirmation) with reload resilience.
3. Loyalty point earning & voucher redemption must be strictly concurrency-safe (never allow negative balances or double-redemption under concurrent clicks).

## Decisions
1. **Strict Backend Preservation & Additive Migrations**: Zero existing migrations, tables, or `ISeatHoldStrategy` implementations were modified or deleted. All new domain capabilities (`food_items`, `order_food_items`, `notifications`, `favorites`, `membership_tiers`, `loyalty_transactions`, `user_vouchers`, `review_reports`) were added via additive EF Core migrations.
2. **Payment Gateway Abstraction (`IPaymentGateway`)**: Introduced `IPaymentGateway` with `MockPaymentGateway` as the zero-config fallback and `VnPaySandboxPaymentGateway` (HMAC-SHA512 signed redirect + return verification) activated purely via config.
3. **Concurrency-Safe Loyalty Ledger**: Both `AwardBookingPointsAsync` and `RedeemPointsForVoucherAsync` acquire a PostgreSQL row-level pessimistic lock (`SELECT * FROM users WHERE id = {0} FOR UPDATE`) inside a `ReadCommitted` transaction paired with a filtered unique index `(user_id, idempotency_key) WHERE idempotency_key IS NOT NULL` on `loyalty_transactions`. Verified with a 5-way parallel Testcontainers concurrency test.
4. **Rule-Based Recommendations on Redis Cache-Aside**: Personalized movie recommendations weight confirmed booking genres (`×2`), watchlist genres (`×1`), and currently viewed movie genres (`×3`), cached 5 minutes per user in Redis.

## Consequences
- Zero regressions to existing hot-path booking/search/cache benchmarks.
- Loyalty balance is mathematically prevented from going negative under concurrent requests.
- Switching from VNPay Sandbox to production payment gateways requires only configuration, not code rewrites.
