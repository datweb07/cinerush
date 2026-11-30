# CineRush — Metrics Ledger (Bằng chứng Hiệu năng Đo đạc Thật)

> [!IMPORTANT]
> **QUY TẮC TRUNG THỰC SỐ LIỆU:** Toàn bộ số liệu dưới đây được đo trực tiếp bằng bộ script [`/loadtests`](../loadtests) (k6) và PostgreSQL `EXPLAIN (ANALYZE, BUFFERS)` lưu nguyên bản tại [`loadtests/results/local/`](../loadtests/results/local/) và [`loadtests/results/prod/`](../loadtests/results/prod/). Mọi điểm nghẽn hoặc sai lệch thực nghiệm (ví dụ connection pool saturation ở 500 VUs, giới hạn tập 5 dòng trên Render Free DB) đều được ghi nhận trung thực kèm phân tích nguyên nhân.

---

## Môi trường đo chuẩn

- **Local Controlled Environment:** Windows 11 + Docker Desktop (WSL2), `.NET 10.0 LTS` (`Release`), `PostgreSQL 16`, `Valkey 8`, `RabbitMQ 4`, `k6` (`grafana/k6`).
- **Live Cloud Production Environment:** [https://cinerush-web.onrender.com](https://cinerush-web.onrender.com) (Render Free `0.1 CPU / 512MB RAM` + Managed PostgreSQL + Valkey/Redis + CloudAMQP + Cloudinary + HTTP Email API).
- **Ngày đo:** `2026-11-30`.

---

## Phần I: Bảng tổng hợp 8 kịch bản Local Docker (Heavy Load & 100k Rows)

| # | Kỹ thuật | Chỉ số chính | TRƯỚC | SAU | % Cải thiện | Raw Evidence |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | Chống đặt trùng ghế (500 VUs burst, 4 chiến lược + Testcontainers 20 users) | Distinct-user double-bookings / Pool errors | `Optimistic`: 236 pool errors | `RedisLock`: 1 win, 433 `409`, 66 pool errors | **0 distinct-user double-bookings** (`-72%` DB pool errors w/ Redis lock) | `01-double-booking-*.json` |
| 2 | Redis Cache-Aside + chống Stampede (50 VUs × 20s) | p95 / p50 / RPS | `1245.22 ms` / `767.28 ms` / `62.05 req/s` | `459.73 ms` / `236.58 ms` / `188.18 req/s` | **-63.1% p95**, **3.03× RPS** | `02-cache-*.json` |
| 3 | RabbitMQ Async sau thanh toán (QR + Cloudinary + Email 250ms) | `payment_complete` p95 / p50 / avg | `467.78 ms` / `343.27 ms` / `364.71 ms` | `97.53 ms` / `60.90 ms` / `66.42 ms` | **-79.2% p95**, **-82.3% p50** (5.5× avg) | `03-queue-*.json` |
| 4 | Tìm kiếm trên **100,000 phim** (`ILIKE` vs PostgreSQL FTS + `pg_trgm` GIN) | SQL `EXPLAIN` / HTTP p95 / RPS | SQL `61.441 ms` (`5,909` bufs) · HTTP `1744.38 ms` (`17.44 RPS`) | FTS SQL `0.392 ms` (`68` bufs) · Trgm `2.992 ms` · HTTP `490.70 ms` (`55.42 RPS`) | **-99.4% SQL (157×)** · **-71.9% HTTP p95** · **3.18× RPS** | `explain-100k.txt`, `04-search-*.json` |
| 5 | Tối ưu DB trên **100,000 phim** (`OFFSET 25,000` vs Keyset Cursor) | SQL `EXPLAIN` / HTTP p95 / RPS | SQL `34.102 ms` (`5,819` bufs) · HTTP `484.72 ms` (`55.55 RPS`) | SQL `0.164 ms` (`15` bufs) · HTTP `434.85 ms` (`66.50 RPS`) | **-99.5% SQL (208×, 388× ít buffers)** · **-10.3% HTTP p95** · **+19.7% RPS** | `explain-100k.txt`, `05-page-*.json` |
| 6 | SignalR + Valkey Backplane (2 instances sau Nginx `ip_hash`) | Concurrent WS / Negotiate p95 | Single instance (no fan-out scale) | `100` concurrent VUs, `200/200` WS `101` (`0%` err), `86.16 ms` p95 | **100% WS handshake pass** across 2 instances | `06-signalr-backplane.json` |
| 7 | Idempotency Key (10× retries) & Rate Limiter (`429`) | Duplicate orders / HTTP `429` | Không bảo vệ → dễ tạo đơn trùng | 10 retries → **1 booking**, **9× `X-Idempotency-Replayed: true`**, burst → `429` | **0 duplicate orders** (`15/15` checks pass) | `07-idempotency-ratelimit.json` |
| 8 | Output Caching & Brotli/Gzip Compression (30 VUs × 15s) | Wire bytes/req / TTFB p95 / RPS | `1,674 B/req` · TTFB `765.64 ms` · `58.61 RPS` | `988 B/req` · TTFB `295.67 ms` · `154.20 RPS` | **-41.0% wire transfer**, **-61.4% TTFB p95**, **2.63× RPS** | `08-unoptimized.json`, `08-optimized.json` |

---

## Chi tiết từng kịch bản & Phân tích kỹ thuật

### 1. Chống đặt trùng ghế (Double-Booking Prevention — 4 chiến lược)
- **Mục tiêu:** Đảm bảo không bao giờ bán trùng cùng 1 ghế cho 2 người dùng khác nhau khi có hàng trăm request cùng lúc.
- **Kết quả đo local (500 VUs burst vào cùng 1 ghế, `loadtests/01-double-booking.js`):**

  | Chiến lược | VUs | `200 OK` (`hold_wins`) | `409 Conflict` | Lỗi khác (pool/socket) | `200` p95 (ms) | Overall p95 (ms) | RPS |
  | :--- | :-: | :-: | :-: | :-: | :-: | :-: | :-: |
  | `OptimisticConcurrency` (`xmin`) | 500 | 2* | 262 | 236 | 238.51 | 6401.28 | 29.57 |
  | `PessimisticLock` (`FOR UPDATE`) | 500 | 3* | 342 | 155 | 178.28 | 5943.61 | 32.83 |
  | `UniqueConstraint` (`23505`) | 500 | 3* | 267 | 230 | 153.54 | 6830.28 | 32.18 |
  | `RedisDistributedLock` (`SET NX`) | 500 | **1** | **433** | **66** | **147.89** | 6482.02 | 30.98 |

- **Ghi chú trung thực về kết quả 500 VUs (Bài học kỹ thuật thực tế):**
  1. **Tại sao `hold_wins = 2–3` ở 3 chiến lược DB?** Script `01-double-booking.js` cấp tối đa `userPoolSize = 100` JWT token cho 500 VUs (tức 5 VUs dùng chung 1 `userId`). Vì domain rule `ShowtimeSeat.Hold()` chủ đích cho phép **chính người dùng đang giữ ghế** được gia hạn TTL của mình (idempotent hold refresh), các VU trùng `userId` với người thắng đã gia hạn hợp lệ và nhận `200 OK` — **không có 2 user khác nhau nào cùng giữ 1 ghế**.
  2. **Bằng chứng tuyệt đối `1 win / N-1 conflicts` với các user hoàn toàn phân biệt:**
     - **Testcontainers Integration Tests** (`BookingConcurrencyAndIdempotencyTests`): 20 distinct users × cả 4 chiến lược → **chính xác 1 win / 19 conflicts / 0 double-bookings**.
     - **Live Production** (`prod-write_verify.json`): 10 distinct users trên Render + PostgreSQL thật → **chính xác 1 win / 9 conflicts / 0 double-bookings**.
  3. **Tại sao `RedisDistributedLock` có ít lỗi khác nhất (`66` so với `155–236`)?** Khi 500 request ập vào cùng lúc, Npgsql connection pool mặc định (100 kết nối) bị bão hòa ở 3 chiến lược DB-only. `RedisDistributedLock` chặn sớm 433 request tranh chấp ngay tại Valkey/Redis **trước khi mở kết nối PostgreSQL**, giảm **72%** lỗi bão hòa pool (`236 → 66`).

### 2. Redis Cache-Aside + Chống Cache Stampede
- **Giải pháp:** `RedisCacheAsideService` dùng `SemaphoreSlim` single-flight per key + TTL jitter +/-10% + O(1) versioned namespace invalidation (`INCR cinerush:ver:movies`).
- **Kết quả đo Local (50 VUs × 20s, 0% errors):**
  - **TRƯỚC (`X-Cache-Bypass: true`):** `p50 = 767.28 ms`, `p95 = 1245.22 ms`, `RPS = 62.05 req/s` (1,274 requests).
  - **SAU (Redis Cache-Aside):** `p50 = 236.58 ms`, `p95 = 459.73 ms`, `RPS = 188.18 req/s` (3,773 requests).
  - **Cải thiện:** **-63.1% p95 latency**, **-69.2% p50**, **3.03× throughput (+203.3% RPS)**.

### 3. Message Queue (RabbitMQ) cho tác vụ sau thanh toán (QR + Cloudinary + Email)
- **Cấu hình đo:** `Email__SimulatedHttpDelayMs=250` mô phỏng độ trễ API email ngoài; 15 giao dịch đặt vé thật end-to-end (0% errors).
- **Kết quả đo (`payment_complete_duration_ms`):**
  - **TRƯỚC (`X-PostCheckout-Mode: sync`):** `p50 = 343.27 ms`, `p95 = 467.78 ms`, `avg = 364.71 ms`, `max = 714.72 ms`.
  - **SAU (`X-PostCheckout-Mode: async`, RabbitMQ durable queue + consumer):** `p50 = 60.90 ms`, `p95 = 97.53 ms`, `avg = 66.42 ms`, `max = 129.87 ms`.
  - **Cải thiện:** **-79.2% p95 checkout latency**, **-82.3% p50**, **5.5× nhanh hơn ở avg**.
  - *(Độ bền Retry 3 lần + Dead-Letter Queue + Idempotent `processed_messages` đã được chứng minh tự động bởi `RabbitMqConsumerTests`.)*

### 4. Tìm kiếm trên 100,000 phim: `ILIKE` vs PostgreSQL FTS + `pg_trgm` GIN
- **SQL `EXPLAIN (ANALYZE, BUFFERS)` trên 100,000 dòng (`loadtests/results/local/explain-100k.txt`):**
  - **TRƯỚC (`ILIKE '%Interstellar%'`):** `Parallel Seq Scan on movies`, `shared hit = 5,909 buffers`, **`Execution Time = 61.441 ms`**.
  - **SAU (FTS `ix_movies_search_vector_gin`):** `Bitmap Index Scan`, `shared hit = 68 buffers`, **`Execution Time = 0.392 ms`** (**-99.4% / 156.7× nhanh hơn**, giảm 86.9× buffer reads).
  - **SAU (Fuzzy gõ sai chính tả `'Interstelar'` qua `ix_movies_title_trgm` GIN):** `Bitmap Index Scan`, `shared hit = 391 buffers`, **`Execution Time = 2.992 ms`** (**-95.1% / 20.5× nhanh hơn**).
- **HTTP End-to-End k6 trên 100,000 dòng (20 VUs × 15s, 0% errors):**
  - `NaiveLike`: `p50 = 1069.15 ms`, `p95 = 1744.38 ms`, `RPS = 17.44 req/s`.
  - `FtsTrgm`: `p50 = 358.96 ms`, `p95 = 490.70 ms`, `RPS = 55.42 req/s` (**-71.9% HTTP p95**, **3.18× RPS**).
  - *(Ghi chú: Benchmark tùy chọn với Elasticsearch local không chạy trong lần đo này; xem phân tích trade-off chi tiết tại [ADR-008](./adr/008-observability-and-elasticsearch-tradeoff.md).)*

### 5. Tối ưu DB trên 100,000 phim: Deep `OFFSET 25,000` vs Keyset Cursor Seek
- **SQL `EXPLAIN (ANALYZE, BUFFERS)` (`explain-100k.txt`):**
  - **TRƯỚC (`OFFSET 25000 LIMIT 12`):** `Seq Scan` + `top-N heapsort (4091kB)`, `shared hit = 5,819 buffers`, **`Execution Time = 34.102 ms`**.
  - **SAU (Keyset Cursor `ix_movies_status_release_date_id`):** `Index Scan`, `shared hit = 15 buffers`, **`Execution Time = 0.164 ms`** (**-99.5% / 207.9× nhanh hơn**, giảm **388×** số trang buffer phải đọc!).
- **HTTP End-to-End k6 (20 VUs × 15s, 0% errors):**
  - `offset`: `p50 = 357.57 ms`, `p95 = 484.72 ms`, `RPS = 55.55 req/s`.
  - `keyset`: `p50 = 293.03 ms`, `p95 = 434.85 ms`, `RPS = 66.50 req/s` (**-10.3% HTTP p95**, **-18.1% p50**, **+19.7% RPS** — phần lớn độ trễ HTTP còn lại nằm ở tầng mạng Docker + JSON serialization).

### 6. SignalR + Valkey Backplane (2 instances sau Nginx `ip_hash`)
- **Kết quả đo (`06-signalr-backplane.json`):** `100` concurrent VUs, **200/200** `negotiate 200 OK` và **200/200** WebSocket `101 Switching Protocols` (**0% lỗi**), `negotiate p95 = 86.16 ms`, `ws_connecting p95 = 86.63 ms`, giữ kết nối ổn định 15 giây qua cụm 2 instance sau Nginx. *(Ghi chú: kịch bản chỉ mở viewer WS nên chưa có writer song song để ghi nhận `signalr_broadcast_latency_ms`.)*

### 7. Rate Limiting & Idempotency Key (10× Retries)
- **Kết quả đo (`07-idempotency-ratelimit.json`):** **15/15 checks đạt 100%**:
  - 10 lần gửi lại liên tiếp với cùng `Idempotency-Key` → tạo đúng **1 `bookingId` duy nhất (`0 duplicate orders`)**, 9 lần sau trả về **`X-Idempotency-Replayed: true`**.
  - Burst request vượt ngưỡng bị chặn đúng bằng **`HTTP 429 Too Many Requests`** (`RATE_LIMIT_EXCEEDED`).

### 8. Output Caching & Response Compression (Brotli / Gzip)
- **Kết quả đo Local (30 VUs × 15s, 0% errors):**
  - **TRƯỚC (`X-Cache-Bypass: true`, `Accept-Encoding: identity`):** `p50 = 479.25 ms`, `p95 = 775.31 ms`, `TTFB p95 = 765.64 ms`, `RPS = 58.61 req/s`, wire transfer = **`1,674 B/req`** (`1,508,274 B / 901 reqs`).
  - **SAU (OutputCache + `Accept-Encoding: br, gzip`):** `p50 = 169.73 ms`, `p95 = 313.24 ms`, `TTFB p95 = 295.67 ms`, `RPS = 154.20 req/s`, wire transfer = **`988 B/req`** (`2,313,621 B / 2,341 reqs`).
  - **Cải thiện:** **-41.0% wire transfer bytes/req**, **-61.4% TTFB p95**, **-59.6% total p95**, **2.63× RPS (+163.1%)**. *(Lưu ý: `response_body_bytes` trong k6 luôn là `1,388 B` vì k6 tự giải nén `res.body`; dung lượng nén thật trên đường truyền được tính từ `data_received / http_reqs`.)*

---

## Phần II: Live Production Safe Benchmarks (`https://cinerush-web.onrender.com`)

> Đo trực tiếp trên môi trường Production live (Render Free + Cloud PostgreSQL + Valkey/Redis) bằng `./loadtests/run-prod-benchmarks.ps1 -IncludeWriteVerify` (`loadtests/results/prod/SUMMARY.md`).

| Production Probe | p50 | p95 | RPS | Kết quả & Phân tích |
| :--- | :---: | :---: | :---: | :--- |
| Warm-up `/health/ready` | `1st = 1206 ms` | `Warm = 513 ms` | - | `Status = Healthy` (đo qua HTTPS internet thật từ VN → Render) |
| Catalog `cache_before` (Cloud DB trực tiếp) | `562.61 ms` | `884.03 ms` | `10.07 req/s` | `X-Cache-Bypass: true`, TTFB p95 = `884.16 ms` |
| Catalog `cache_after` (Redis + OutputCache) | **`198.76 ms`** | **`273.67 ms`** | **`23.10 req/s`** | **-69.0% p95**, **-70.6% TTFB p95** (`259.93 ms`), **2.29× RPS** |
| Transfer `compress_off` → `compress_on` | `196.64 → 193.84 ms` | `404.30 → 247.02 ms` | `14.61 → 14.89 req/s` | **-38.9% p95**, **-39.8% TTFB p95** (`404.14 → 243.24 ms`) |
| Search `NaiveLike` vs `FtsTrgm` | `557.44 → 655.24 ms` | `870.66 → 825.46 ms` | `7.23 → 5.80 req/s` | DB demo trên prod chỉ có 5 phim nên RTT mạng chiếm đa số; chênh lệch index thật đo ở tập 100k phim Local |
| `write_verify` (10 distinct VUs + 5× Idempotency) | `3482.85 ms` | `4161.21 ms` | - | **Wins = 1, Conflicts = 9 (`0 double-bookings`)**, **5× retry → 1 booking (4× replayed)**, 13/13 checks pass, auto-cleaned |
