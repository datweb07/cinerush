# CineRush - Kiến trúc hệ thống

## Tổng quan

CineRush được thiết kế theo mô hình **Modular Monolith với Clean Architecture** trên **ASP.NET Core (.NET 10 LTS)**, tối ưu cho hạ tầng miễn phí (Render Free Web Service + Supabase/Aiven PostgreSQL + Aiven Valkey/Render Key Value + CloudAMQP + Cloudinary + Resend/Brevo).

```mermaid
flowchart TB
    subgraph Clients["Clients"]
        Browser["Browser (Razor MVC + Bootstrap 5 + TypeScript)"]
        Scanner["Staff Browser (html5-qrcode)"]
        K6["k6 Load Test / Swagger API"]
    end

    subgraph RenderApp["CineRush.Web - Render Free Docker (ASP.NET Core .NET 10)"]
        direction TB
        MW["Middleware: CorrelationId, Serilog, RateLimiter, Idempotency, Compression, OutputCache"]
        MVC["MVC Controllers & Razor Views"]
        API["Versioned REST API (/api/v1) + Swagger"]
        Hub["SignalR Hubs (SeatHub, NotificationHub)"]
        BG["In-Process BackgroundServices: RabbitMQ Consumer + SeatHoldSweeper"]
        Obs["/health/live, /health/ready, /metrics (OTel/Prometheus)"]
    end

    subgraph Layers["Clean Architecture"]
        App["CineRush.Application (Use Cases, DTOs, Validators, Interfaces)"]
        Dom["CineRush.Domain (Entities, Domain Rules, Enums)"]
        Infra["CineRush.Infrastructure (EF Core, Redis, RabbitMQ, Cloudinary, Email, Payment)"]
    end

    subgraph FreeCloud["Free-Tier External Services"]
        PG[("PostgreSQL (Supabase / Aiven)\n+ FTS & pg_trgm")]
        Redis[("Valkey / Redis (Aiven / Render)\nCache, Seat Lock, SignalR Backplane")]
        RMQ[["RabbitMQ (CloudAMQP)\nFallback: Channel in-process"]]
        Cloud["Cloudinary\nMovie Posters & QR Images"]
        Email["Resend / Brevo\n(HTTP Email API)"]
        Grafana["Grafana Cloud / Local Prom+Grafana"]
    end

    subgraph LocalOnly["Local Docker Compose Only (Benchmark)"]
        ES[("Elasticsearch / OpenSearch")]
    end

    Browser --> MW
    Scanner --> MW
    K6 --> MW
    MW --> MVC & API & Hub
    MVC & API & Hub & BG --> App
    App --> Dom
    Infra --> App
    Infra --> Dom
    RenderApp -. DI Composition Root .-> Infra

    Infra --> PG & Redis & RMQ & Cloud & Email
    Infra -. Local Benchmark .-> ES
    Obs --> Grafana
```

## Quy tắc phụ thuộc (Dependency Rule)

| Project | Phụ thuộc | Vai trò |
| :--- | :--- | :--- |
| `CineRush.Domain` | Không phụ thuộc project nào | Entities, Enums, Domain Rules, DomainException |
| `CineRush.Application` | `CineRush.Domain` | Use cases, DTOs, Validators, Ports/Interfaces |
| `CineRush.Infrastructure` | `CineRush.Application`, `CineRush.Domain` | EF Core (Npgsql), Identity, Redis/Valkey, RabbitMQ, Cloudinary, Email HTTP API, Mock Payment |
| `CineRush.Web` | `CineRush.Application`, `CineRush.Infrastructure` | MVC Views, REST API, SignalR Hubs, Middleware, DI Composition Root |

## Quyết định hạ tầng Free-Tier

1. **Lưu trữ ảnh (Cloudinary):** Thay vì lưu lên filesystem cục bộ của Render (bị xóa mỗi lần restart/deploy), ảnh poster phim và ảnh mã QR vé được upload qua `IImageStorageService` triển khai bằng **Cloudinary** (free tier hỗ trợ CDN + transform ảnh tự động).
2. **Chịu Cold Start (Render Free):**
   - Thời hạn giữ ghế (`hold_expires_at`) được lưu bền vững trong PostgreSQL, kiểm tra lười khi đọc (`IsEffectivelyAvailable`) kết hợp `SeatHoldSweeper` chạy định kỳ.
   - Mất dữ liệu cache trên Redis/Valkey không làm mất trạng thái đặt vé hay sai dữ liệu thanh toán.
3. **In-Process Consumer (`BackgroundService`):** Chạy consumer RabbitMQ trong cùng web process vì Render Free không có background worker miễn phí, có fallback dùng `System.Threading.Channels` khi dev offline.


---

## Mở rộng Kiến trúc Productization (Phases 1–9)

1. **Booking Wizard & Shared POS Pipeline**: Cả khách hàng online (Booking Wizard 4 bước bằng TypeScript lưu trạng thái qua `sessionStorage`) và nhân viên bán vé tại quầy (`/Staff/Pos`) đều đi qua cùng `ISeatHoldStrategy` + `IBookingService`, đảm bảo không bao giờ trùng ghế và đồng bộ sơ đồ ghế tức thì qua SignalR.
2. **Loyalty Ledger & Concurrency Control**: `LoyaltyService` khóa dòng user (`SELECT ... FOR UPDATE`) trong PostgreSQL kết hợp filtered unique index `(user_id, idempotency_key)` để đảm bảo tích/đổi điểm không bao giờ âm hay trừ trùng.
3. **Cold-Start-Safe Maintenance (`CinemaMaintenanceHostedService`)**: 1 `BackgroundService` nhẹ chạy chu kỳ 10 phút thực hiện: tự chuyển `ComingSoon → NowShowing` + gửi nhắc Watchlist, gửi nhắc suất chiếu trước 2 giờ (chống trùng qua bảng `notifications`), dọn token/idempotency cũ và tự bù điểm thưởng.
4. **SEO, Security & Business Observability**:
   - SEO: `/robots.txt`, `/sitemap.xml` (cache Redis 10 phút), OpenGraph/Twitter Card, Canonical URL, JSON-LD `schema.org/Movie`.
   - Security: Security Headers + CSP, Cookie Consent, `PiiMasker`, `ImageUploadValidator` (kiểm tra magic bytes).
   - Observability: `CineRushBusinessMetrics` (`Meter("CineRush.Business")`) xuất metrics nghiệp vụ (đơn xác nhận, doanh thu, POS, loyalty, check-in) qua `/metrics` Prometheus, kèm công cụ **Peek & Replay DLQ** cho Admin trong `/Admin/SystemMonitor`.
   - PWA & Calendar: `manifest.json`, `sw.js`, `offline.html` và tải lịch suất chiếu `.ics` (RFC 5545).


---

## Extended Architecture Capabilities (Minimalist UI, 3D Seat Preview & Full Cinema Operations)

- **Design System**: Light-first Google-inspired tokens (`wwwroot/css/design-system.css`, `4.26 KB gzip`) layered over Bootstrap 5.3.3 with optional dark mode and semantic seat state selectors (`.seat[data-state][data-type]`).
- **Lazy 3D Auditorium (`Three.js`)**: Separated ESM bundle (`wwwroot/js/dist/seat3d/seat3dEntry.js`, `141.4 KB gzip`, `0 B` for 2D users) subscribing to the shared TypeScript `SeatStore` and SignalR hub, backed by cached static room geometry (`GET /api/v1/showtimes/{id}/room-layout` with Redis cache-aside, Output Cache, and `ETag`).
- **Configurable Pricing & Booking Rules**: Pure domain `PricingEngine` and `BookingRulesEngine` enforce online cutoff, max seats per user/showtime, age restrictions (T16/T18 + youth curfew), orphan-seat checks, one-time hold extension, and immutable `PriceBreakdownJson` snapshots.
- **Financial Safety & Bulk Operations**: Append-only `WalletLedgerEntry` with `SELECT ... FOR UPDATE`, idempotent RabbitMQ bulk showtime cancellation (`cinerush.showtime.cancelled` + in-process `Channel<T>` fallback), zero-dependency `%PDF-1.4` VAT invoice generation, and Decree 13/2023/ND-CP data export & account anonymization.
