# ADR-012: Minimalist Google-Inspired Design System & Semantic Seat States

- **Status**: Accepted
- **Date**: 2026-12-09

## Context
CineRush previously used a dark-first theme (`#e50914` red brand, dark hero scrims, Bootstrap `btn-*` utility classes to represent seat availability). This created visual clutter, inconsistent contrast, and tight coupling between Bootstrap button variants and seat state logic in `seatSelection.ts`.

## Decision
1. **Light-First Design Tokens**: Adopt a Google Landing Page aesthetic (`#FFFFFF` canvas, `#F8F9FA` subtle surfaces, `#202124` primary ink and black pill CTAs, `#5F6368` secondary ink, `#DADCE0` hairline borders, restrained semantic accents `#1A73E8`, `#1E8E3E`, `#F9AB00`, `#D93025`), while retaining dark mode as an optional toggle backed by the exact same CSS custom properties.
2. **Keep Bootstrap 5.3.3 Foundation**: Override Bootstrap utilities via tokens in `wwwroot/css/design-system.css` without introducing any new CSS/UI framework.
3. **Semantic Seat Map Classes**: Replace Bootstrap `btn-*` toggling with semantic attributes `.seat[data-state="available|selected|held|sold"][data-type="standard|vip|couple|accessible"]` plus non-color iconography/labels for WCAG AA accessibility.
4. **Development-Only Style Guide**: Provide `/dev/styleguide` gated by `IWebHostEnvironment.IsDevelopment()` and document all tokens/components in `docs/DESIGN_SYSTEM.md`.

## Consequences
- Smaller, cleaner CSS (`design-system.css` 4.26 KB gzip, `site.css` 1.52 KB gzip).
- Decoupled seat rendering allows both 2D DOM and 3D WebGL canvas to subscribe cleanly to a single `SeatStore`.
- Transactional HTML email templates (`EmailTemplateBuilder.cs`) aligned with the light-first wordmark and include 1-click unsubscribe links.
