# ADR-014: Configurable Ticket Categories, Surcharges, and Immutable Price Snapshots

- **Status**: Accepted
- **Date**: 2026-12-09

## Context
Hard-coding VIP (`x1.25`) and Couple (`x2.10`) multipliers or assuming a single adult ticket price prevents cinemas from running flat-rate promo days, format surcharges (IMAX/Dolby), or Student/U22/Child/Senior pricing with counter ID verification. Changing pricing rules must also never mutate historical orders.

## Decision
1. **Additive Domain Configuration Tables**: Introduce `ticket_categories`, `seat_surcharge_rules`, and `cancellation_policy_tiers`, and extend `pricing_rules` with `days_of_week_mask`, `valid_from`/`valid_to`, `cinema_id`, `experience`, `ticket_category_code`, and `flat_override_price`.
2. **Backward-Compatible Defaults**: Seed `SeatSurchargeRule` defaults reproducing exact `Standard x1.0 / VIP x1.25 / Couple x2.10` and keep `Showtime.CalculateSeatPrice(SeatType)` intact so existing tests and benchmarks remain unchanged.
3. **Vietnamese Cinema Channel Reality**: Default `ADULT`/`MEMBER` to `OnlineEnabled = true` and `STUDENT`/`CHILD`/`SENIOR` to `PosEnabled = true, OnlineEnabled = false, RequiresIdCheck = true`, while letting admins toggle online availability and automatically surfacing ID-check warnings at checkout, e-ticket, and staff QR check-in.
4. **Immutable Price Breakdown Snapshot**: Serialize the itemized breakdown (per-seat list price, surcharge, category discount, F&B, voucher, VAT-included flag, timestamp) into `Booking.PriceBreakdownJson` at purchase time so future admin price changes never alter historical orders.

## Consequences
- Pricing logic is isolated in pure domain `PricingEngine` and `BookingRulesEngine` (fully unit-tested).
- All operational thresholds (`OnlineSalesCutoffMinutes`, `MaxSeatsPerUserPerShowtime`, `HoldExtendMinutes`, `EnforceAgeRestriction`, `EnforceNoOrphanSeat`, `YouthCurfewHour`) are admin-configurable via `SystemSetting`.
