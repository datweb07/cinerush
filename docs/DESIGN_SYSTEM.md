# CineRush Design System

> Phong cách tối giản kiểu trang landing của Google: **nền trắng, chữ đen, khoảng trắng hào phóng, màu nhấn tiết chế, mỗi màn hình một hành động chính**.
> Xây dựng trên nền **Bootstrap 5.3.3** (grid, utilities, dropdown/modal/collapse JS) và ghi đè hoàn toàn bằng CSS custom properties (`--cr-*`).

---

## 1. Nguyên tắc cốt lõi

1. **Chữ là nhân vật chính**: Phân cấp bằng kích thước, độ thoáng (whitespace) và sắc độ xám thay vì khung viền, bóng đổ hay nền màu.
2. **Mỗi màn hình một hành động chính**: Một nút chính đen đặc (`.btn-cr-primary` / `.btn-brand`), các hành động phụ dùng nút viền mảnh hoặc liên kết văn bản.
3. **Không chồng chữ lên ảnh**: Poster phim tỉ lệ `2:3` sạch, bo góc `12px`; tiêu đề và metadata đặt bên dưới ảnh.
4. **Không gradient, không scrim đen, không glow**: Tách nhóm bằng đường kẻ mảnh `1px solid var(--cr-border)` và khoảng trắng.
5. **Trạng thái không chỉ dựa vào màu**: Mọi trạng thái (ghế, cảnh báo, lỗi, nhãn tuổi) phải đi kèm chữ, biểu tượng hoặc hoa văn.
6. **Light-first, Dark mode tuỳ chọn**: Mặc định `data-bs-theme="light"`, lưu tuỳ chọn người dùng tại `localStorage["cinerush_theme"]`, dùng chung bộ token `--cr-*`.

---

## 2. Design Tokens

### 2.1 Bảng màu (Color Palette)

| Token | Light (Mặc định) | Dark (Tuỳ chọn) | Ý nghĩa sử dụng |
|---|---|---|---|
| `--cr-bg` | `#FFFFFF` | `#131314` | Nền trang chính |
| `--cr-surface` | `#FFFFFF` | `#1E1F20` | Mặt phẳng card, dropdown, modal |
| `--cr-surface-subtle` | `#F8F9FA` | `#242527` | Mặt phẳng phụ (footer, header bảng, input phụ) |
| `--cr-surface-hover` | `#F1F3F4` | `#2E3033` | Trạng thái hover nhẹ |
| `--cr-text` | `#202124` | `#E8EAED` | Chữ chính (tương phản > 15:1 trên nền sáng) |
| `--cr-text-muted` | `#5F6368` | `#9AA0A6` | Chữ phụ, metadata (tương phản >= 5.7:1, đạt WCAG AA) |
| `--cr-border` | `#DADCE0` | `#3C4043` | Đường kẻ mảnh phân nhóm, viền input |
| `--cr-border-subtle` | `#E8EAED` | `#2D2F31` | Đường phân cách nhẹ trong bảng/danh sách |
| `--cr-primary` | `#202124` | `#E8EAED` | Nút hành động chính |
| `--cr-primary-text` | `#FFFFFF` | `#202124` | Chữ trên nút chính |
| `--cr-accent-blue` | `#1A73E8` | `#8AB4F8` | Liên kết, trạng thái đang chọn, focus ring |
| `--cr-accent-green` | `#1E8E3E` | `#81C995` | Thành công, ghế trống, còn nhiều chỗ |
| `--cr-accent-yellow` | `#F9AB00` | `#FDD663` | Cảnh báo, ghế VIP, sắp hết chỗ |
| `--cr-accent-red` | `#D93025` | `#F28B82` | Lỗi, hết vé, hành động nguy hiểm |

> **Lưu ý**: Đã bỏ hoàn toàn màu đỏ brand `#e50914` và nền tối làm mặc định. Biến `--cr-brand` được giữ làm alias trỏ về `--cr-primary` để tương thích ngược trong quá trình chuyển đổi các trang.

### 2.2 Kiểu chữ (Typography)

- **Font**: `Be Vietnam Pro` (hỗ trợ đầy đủ dấu tiếng Việt), `font-display: swap`, chỉ tải các độ đậm `400`, `500`, `600`.
- **Thang kích thước**:
  - Hero: `clamp(2.25rem, 5vw, 3.75rem)` (`36px–60px`), `font-weight: 400`, `letter-spacing: -0.03em`, `line-height: 1.12`.
  - Section title: `clamp(1.25rem, 2vw, 1.5rem)` (`20px–24px`), `font-weight: 500`, `letter-spacing: -0.015em`.
  - Card title: `1rem` (`16px`), `font-weight: 500`, `line-height: 1.4`.
  - Body: `1rem` (`16px`), `font-weight: 400`, `line-height: 1.5`.
  - Meta / Caption: `0.8125rem` (`13px`) – `0.875rem` (`14px`), màu `var(--cr-text-muted)`.
- Hạn chế `font-weight >= 700` và không lạm dụng `text-transform: uppercase`.

### 2.3 Hình khối, Bóng đổ & Chuyển động

- **Bo góc**:
  - Pill (nút, ô tìm kiếm, chip, input bộ lọc): `--cr-radius-pill: 999px`
  - Card / Poster: `--cr-radius-md: 12px`, `--cr-radius-lg: 16px`
- **Bóng đổ** (chỉ dùng cho 3 tình huống):
  - Ô tìm kiếm khi focus / hover: `--cr-shadow-search: 0 1px 6px rgba(32, 33, 36, 0.28)`
  - Dropdown / Popover / Modal: `--cr-shadow-float: 0 4px 16px rgba(32, 33, 36, 0.14)`
  - Hover nhẹ: `--cr-shadow-hover: 0 2px 8px rgba(32, 33, 36, 0.10)`
- **Chuyển động**: `--cr-duration: 180ms`, `--cr-ease: cubic-bezier(0.2, 0, 0, 1)`. Tôn trọng `@media (prefers-reduced-motion: reduce)`.
- **Vùng chạm (Touch target)**: Tối thiểu `44px × 44px` trên di động (`.cr-touch`).

---

## 3. Thành phần chuẩn (Components)

Xem bản mẫu trực tiếp ở môi trường Development tại đường dẫn: `/dev/styleguide`.

- **Buttons**:
  - `.btn-cr-primary` / `.btn-brand`: Nút pill nền đen chữ trắng (hành động chính duy nhất trên màn hình).
  - `.btn-cr-secondary`: Nút pill viền `1px solid var(--cr-border)` nền trong suốt.
  - `.btn-cr-ghost`: Nút chữ không viền, nền `--cr-surface-hover` khi hover.
- **Search Pill (`.cr-search-pill`)**: Ô tìm kiếm dạng viên thuốc cao `52px`, có bóng nhẹ khi focus, hỗ trợ dropdown gợi ý `.cr-suggest-menu` đi kèm điều hướng bàn phím.
- **Quick Chips (`.cr-chip`)**: Nút lọc nhanh dạng pill, chiều cao `>= 40px` (`44px` trên mobile), trạng thái active dùng nền `--cr-accent-blue-soft` và chữ `--cr-accent-blue`.
- **Movie Card (`.cr-movie-card`)**: Không khung viền; poster `2:3` bo góc `12px`, tiêu đề `16px/500`, 1 dòng meta xám (`Thể loại · Thời lượng · Nhãn tuổi`).
- **Poster Rail (`.cr-poster-rail`)**: Hàng cuộn ngang có `scroll-snap-type: x proximity`, tự co giãn 2 cột trên mobile và 4–5 cột trên desktop.
- **Underline Tabs (`.cr-tabs`)**: Tab gạch chân mảnh `2px` màu `--cr-accent-blue` khi active.
- **Flat Table (`.cr-table`)**: Bảng phẳng không viền ô dọc, chỉ có đường kẻ ngang mảnh `1px solid var(--cr-border-subtle)`.
- **Toast / Snackbar**: Neo góc dưới bên trái (`bottom-0 start-0`), màu tương phản cao, tự ẩn.
- **Header & Footer**:
  - Header trắng cao `64px`, sticky, chỉ xuất hiện đường kẻ dưới `1px` khi trang được cuộn (`.is-scrolled`), logo dạng chữ đơn giản (wordmark).
  - Footer 2 tầng nền `--cr-surface-subtle`: tầng 1 vị trí/ngôn ngữ/hotline; tầng 2 liên kết điều hướng ngang.

---

## 4. Nên làm & Không nên làm (Do / Don't)

| Nên làm (Do) | Không nên làm (Don't) |
|---|---|
| Dùng nền `#FFFFFF`, khoảng trắng rộng giữa các section (`48px–72px`). | Dùng nền tối mặc định hoặc lồng nhiều lớp card có viền + bóng nặng. |
| Đặt tiêu đề & thông tin phim bên dưới poster `2:3`. | Chồng chữ, badge, nút bấm hoặc lớp phủ đen (scrim) lên ảnh poster. |
| Dùng tối đa 1 nút chính màu đen trên mỗi khu vực hành động. | Tô màu đỏ/xanh chói cho mọi nút trên cùng một màn hình. |
| Kết hợp màu + chữ/icon để biểu thị trạng thái (ghế, nhãn tuổi, lỗi). | Chỉ dùng màu sắc đơn lẻ khiến người khiếm thị màu không phân biệt được. |
| Viết ngôn ngữ tự nhiên cho khách hàng ("Giữ ghế trong 8 phút"). | Để lộ thuật ngữ kỹ thuật (Redis, RabbitMQ, double-booking, mock) ra UI. |
| Giữ nguyên các `id`, `data-*` mà TypeScript/Playwright E2E đang dùng. | Xoá hoặc đổi tên hook DOM mà không cập nhật đồng bộ TS/E2E. |


---

## Royal Blue Brand Accent & Light/Dark Harmonization Update

- **Brand Ink / Paper / Royal**: Light mode uses Ivory Paper (`#FDFDFD`), pure white elevated cards (`#FFFFFF`), Charcoal Ink (`#0A0A0A`), and **Royal Blue (`#134BCE`)** as the sole brand accent (links, focus ring, selected tabs/seats 2D & 3D, active wizard step, active chips, and 1–2 hero highlight words via `.cr-accent-word`).
- **Dark Mode Charcoal**: True charcoal `#0A0A0A` canvas, `#141416` elevated cards, `#F5F5F7` ink, and a WCAG-harmonized lighter Royal Blue (`#6C9BFF` with `#0A0A0A` dark ink on filled states) — verified **44/44 PASS** by `npm run check:contrast` (see [COLOR_CONTRAST.md](./COLOR_CONTRAST.md)).
- **3-State Theme Switcher**: Supports Light (default) / Dark / System (`prefers-color-scheme`) with zero flash on load, dynamic `<meta name="theme-color">`, and live `cinerush:theme-changed` updates for Chart.js and Three.js 3D scenes.
