# CineRush Color Contrast & Theme Audit (WCAG 2.1 AA)

Automated verification script: `src/CineRush.Web/scripts/check-color-contrast.mjs` (`npm run check:contrast` in `src/CineRush.Web`).
Source of truth: `src/CineRush.Web/wwwroot/css/design-system.css`.

## 1. Final Token Palette (Light & Dark)

| Role | CSS Token | Light Mode (`#FDFDFD` paper) | Dark Mode (`#0A0A0A` ink) |
| :--- | :--- | :---: | :---: |
| Page background | `--cr-bg` | `#FDFDFD` | `#0A0A0A` |
| Elevated surface / card | `--cr-surface` | `#FFFFFF` | `#141416` |
| Subtle surface | `--cr-surface-subtle` | `#F5F6F8` | `#1C1C1F` |
| Hover surface | `--cr-surface-hover` | `#EBEEF2` | `#26262A` |
| Primary text (ink) | `--cr-text` | `#0A0A0A` | `#F5F5F7` |
| Muted text | `--cr-text-muted` | `#525866` | `#A3A8B3` |
| Subtle text | `--cr-text-subtle` | `#5F6673` | `#8A909E` |
| UI border (inputs/controls) | `--cr-border` | `#8A919E` | `#636873` |
| Hairline divider | `--cr-border-subtle` | `#E2E5EB` | `#2A2A2E` |
| Primary CTA fill / text | `--cr-primary` / `--cr-primary-text` | `#0A0A0A` / `#FDFDFD` | `#F5F5F7` / `#0A0A0A` |
| **Brand Accent: Royal Blue** | `--cr-royal` (`--cr-accent-blue`) | **`#134BCE`** | **`#6C9BFF`** |
| Royal Blue hover | `--cr-royal-hover` | `#0E3AA3` | `#91B5FF` |
| Royal Blue soft tint | `--cr-royal-soft` | `#EBF1FD` | `#16213A` |
| Text on Royal fill | `--cr-royal-text` | `#FFFFFF` | `#0A0A0A` |
| Semantic Green (Success/Available) | `--cr-accent-green` / `-soft` | `#137333` / `#E6F4EA` | `#6DD58C` / `#12281B` |
| Semantic Amber (Warning/VIP) | `--cr-accent-yellow` / `-text` / `-soft` | `#E37400` / `#8A4700` / `#FEF7E0` | `#FBCB4E` / `#FBCB4E` / `#2B220E` |
| Semantic Red (Error/Danger) | `--cr-accent-red` / `-soft` | `#C5221F` / `#FCE8E6` | `#FF8A80` / `#2E1616` |

## 2. Measured WCAG 2.1 Contrast Ratios (44/44 PASS)

| Pair | Light Ratio | Dark Ratio | WCAG AA Min |
| :--- | :---: | :---: | :---: |
| Primary text on page bg | `19.46:1` | `18.18:1` | `4.5:1` |
| Primary text on card surface | `19.80:1` | `16.90:1` | `4.5:1` |
| Muted text on card surface | `7.13:1` | `7.72:1` | `4.5:1` |
| Subtle text on page bg | `5.68:1` | `6.19:1` | `4.5:1` |
| Primary CTA text on CTA fill | `19.46:1` | `18.18:1` | `4.5:1` |
| Royal accent/link on page bg | `7.06:1` | `7.33:1` | `4.5:1` |
| Royal accent/link on card surface | `7.18:1` | `6.81:1` | `4.5:1` |
| Text on Royal button / selected seat | `7.18:1` (`#FFF` on `#134BCE`) | `7.33:1` (`#0A0A0A` on `#6C9BFF`) | `4.5:1` |
| Royal text on Royal soft badge/alert | `6.34:1` | `5.92:1` | `4.5:1` |
| Semantic green text on soft bg | `5.24:1` | `8.58:1` | `4.5:1` |
| Semantic amber text on soft bg | `6.57:1` | `10.28:1` | `4.5:1` |
| Semantic red text on soft bg | `4.92:1` | `7.40:1` | `4.5:1` |
| UI input border on card surface | `3.17:1` | `3.29:1` | `3.0:1` |
| UI VIP amber icon/border on card | `3.10:1` | `12.05:1` | `3.0:1` |
| Tooltip text on tooltip bg | `19.46:1` | `18.18:1` | `4.5:1` |

## 3. Pairs Adjusted During Audit & Rationale
1. **Royal Blue in Dark Mode (`#134BCE` → `#6C9BFF` + `#0A0A0A` ink text)**: Raw `#134BCE` on `#0A0A0A` dark charcoal only reaches ~`2.6:1` (fails AA). Lifting Royal to `#6C9BFF` achieves `7.33:1` for links/focus rings and `7.33:1` with dark `#0A0A0A` text on filled Royal buttons & selected seats.
2. **Dark Mode Input Border (`#5C616B` → `#636873`)**: Automated audit flagged `#5C616B` on `#141416` at `2.96:1` (< `3.0:1` UI component threshold). Lightening to `#636873` raised it to `3.29:1`.
3. **Light Mode Semantic Green/Amber/Red**: Deepened from `#1E8E3E`/`#F9AB00`/`#D93025` to `#137333`/`#E37400` (`#8A4700` text)/`#C5221F` so soft-tinted alerts and badges all clear `>= 4.9:1`.
4. **Selected Seat & Wizard Step Pill Text**: Replaced hardcoded `#ffffff` with `var(--cr-royal-text)` so Dark Mode selected seats render crisp `#0A0A0A` on `#6C9BFF` instead of low-contrast white-on-light-blue.

## 4. Documented Hardcoded-Color Allowlist
- `Views/Account/Login.cshtml` (`#EA4335`, `#34A853`, `#4A90E2`, `#FBBC05`): Official Google OAuth brand SVG mark.
- `wwwroot/css/site.css` (`@media print` `#ffffff`/`#000000`/`#cccccc`): Physical paper print e-ticket override (always light).
- `wwwroot/ts/pages/ticketConfirmation.ts`: Downloadable PNG e-ticket canvas (always light paper `#FDFDFD`, `#0A0A0A`, `#134BCE`, `#525866`).
- `src/CineRush.Infrastructure/External/EmailTemplateBuilder.cs`: Inline HTML transactional emails (email clients strip CSS variables; always light paper `#FDFDFD`, `#0A0A0A`, `#134BCE`).
- `wwwroot/ts/seat3d/cinemaScene3d.ts`: Dark cinema room backdrop/exit-sign/row-label ambient textures (seat accent colors read dynamically from `--cr-royal`, `--cr-accent-green`, `--cr-accent-yellow`).
