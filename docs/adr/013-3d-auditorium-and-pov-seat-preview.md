# ADR-013: 3D Auditorium Room & "View from Seat" (POV) Preview

- **Status**: Accepted
- **Date**: 2026-12-09

## Context
Online moviegoers struggle to judge actual screen size, viewing angle, and row elevation from a flat 2D grid. However, introducing WebGL must never regress 2D booking reliability, bundle size for 2D users, accessibility, or backend concurrency guarantees.

## Decision
1. **Progressive Enhancement over 2D Source of Truth**: Keep the 2D DOM seat grid as the canonical accessible fallback (keyboard/screen-reader) and share state with the 3D scene via a single TypeScript `SeatStore` + SignalR `applyRealtimeChanges`.
2. **Strict Lazy-Loaded Three.js Chunk**: Bundle Three.js separately via esbuild ESM (`wwwroot/js/dist/seat3d/seat3dEntry.js`, measured **141.4 KB gzip**, well under the 250 KB budget). Users in 2D mode download **0 bytes** of Three.js.
3. **Separated Static Geometry API**: Add nullable/default 3D geometry columns on `Auditorium` and `Seat.IsAccessible`, served via `GET /api/v1/showtimes/{id}/room-layout` with Redis cache-aside (`auditoriumId + layoutVersion`), Output Cache, and `ETag`/`304 Not Modified`. Live availability stays exclusively on `GET /api/v1/showtimes/{id}/seats` and SignalR.
4. **Preview-Before-Select & Fixed-FOV POV**: Tapping a seat flies the camera along a parabolic arc to eye height (~1.1 m above the seat's riser) with a **fixed 48° FOV** so front vs. back rows accurately reflect screen size. Selection requires explicit confirmation ("Chọn ghế này" / Enter / double-tap) to prevent misclicks.
5. **Performance & Fallback Guardrails**: Use `InstancedMesh` per seat type, static movie backdrop textures (no video texture), render-on-demand, `webglcontextlost` recovery, admin feature flag (`feature.seat3d.enabled`), and automatic fallback to 2D on `prefers-reduced-motion`, `saveData`, low-end hardware, or missing WebGL2.

## Consequences
- Zero impact on backend lock strategies (`ISeatHoldStrategy`) or 2D Lighthouse/bundle performance.
- Pure TypeScript `viewQuality.ts` (SMPTE/THX viewing-angle guidance) and `seatStore.ts` are unit-tested with Vitest (9/9 passing), plus Playwright SwiftShader smoke & fallback tests.
- We report technical metrics only (bundle size, draw calls, memory stability) and make no unmeasured claims about conversion lift.
