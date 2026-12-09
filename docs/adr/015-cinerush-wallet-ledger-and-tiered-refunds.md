# ADR-015: CineRush Wallet Immutable Ledger, Tiered Refunds, and Bulk Showtime Cancellation

- **Status**: Accepted
- **Date**: 2026-12-09

## Context
Real-world cinema ticketing requires tiered cancellation policies (including non-refundable tiers), safe refunds to store credit, gift card redemption, payment retries while seats remain held, and bulk 100% refunds when a cinema cancels a showtime - all without risking double-spends or duplicate refunds under concurrency or Render Free cold starts.

## Decision
1. **Append-Only Wallet Ledger + Row-Level Locking**: Store `WalletAccount.Balance` alongside immutable `WalletLedgerEntry` rows with a unique `IdempotencyKey` index. Every credit/debit executes inside a PostgreSQL transaction using `SELECT * FROM wallet_accounts WHERE user_id = $1 FOR UPDATE`, verified by a 10-way concurrent integration test guaranteeing zero overdrafts/double-spends.
2. **Tiered Cancellation & Non-Refundable Support**: Evaluate active `CancellationPolicyTier` rules ordered by `MinHoursBeforeShowtime` descending (default: `>=24h` 100%, `2–24h` 50%, `<2h` disallowed), persisting `Booking.RefundAmount` and `CancellationReason`.
3. **Idempotent Bulk Showtime Cancellation via RabbitMQ + Channel Fallback**: Reuse the existing `ProcessedMessage` inbox pattern for `ShowtimeCancellationProcessor` (`cinerush.showtime.cancelled` queue + in-process `Channel<T>` fallback) so admin showtime cancellation refunds all confirmed bookings 100%, releases seats, suggests alternative showtimes, and safely deduplicates redeliveries.
4. **Zero-Dependency VAT Receipt PDF**: Generate standards-compliant `%PDF-1.4` VAT invoices/receipts directly in .NET (`InvoiceService`) to stay $0 on Render Free without headless Chromium or commercial PDF licenses.

## Consequences
- Financial state transitions are auditable, idempotent, and concurrency-safe.
- Payment failures during an active seat hold allow seamless retry with another payment method (`VietQR`, `CineRushWallet`, `MoMo`, `VNPay`, etc.) without losing held seats.
