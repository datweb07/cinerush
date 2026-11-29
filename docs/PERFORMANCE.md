# CineRush — Metrics Ledger (Bằng chứng Hiệu năng Đo đạc Thật)

> [!IMPORTANT]
> **QUY TẮC TRUNG THỰC SỐ LIỆU:** Mọi con số ghi vào tài liệu này **bắt buộc đến từ kết quả chạy thật** trên máy hoặc môi trường cloud của bạn bằng bộ script `/loadtests` và SQL `EXPLAIN (ANALYZE, BUFFERS)`. Tuyệt đối không bịa hoặc ước lượng số liệu. Nếu một kỹ thuật cho kết quả chậm hơn hoặc không cải thiện như kỳ vọng, hãy ghi nhận trung thực kèm giải thích nguyên nhân — nhà tuyển dụng đánh giá rất cao tư duy đo đạc thực nghiệm.

---

## Môi trường đo chuẩn (Điền thông số máy của bạn trước khi chạy)

- **CPU / RAM / OS:** `[TBD — vd: AMD Ryzen 5 7535HS, 16GB RAM, Windows 11 + Docker Desktop WSL2]`
- **Runtime:** `.NET 10.0 LTS`, `PostgreSQL 16`, `Valkey 8`, `RabbitMQ 4`, `Elasticsearch 8.17 (local only)`
- **Load test tool:** `k6 v[TBD]`
- **Build configuration:** `dotnet run -c Release --project src/CineRush.Web --urls http://localhost:5000` *(luôn benchmark bản `Release`, tắt `RateLimiting__Enabled=false` ở các kịch bản đo raw throughput ngoại trừ Kịch bản #7)*

---

## Bảng tổng hợp 8 kịch bản

| # | Kỹ thuật | Chỉ số chính | TRƯỚC | SAU | % Cải thiện | Script tái hiện |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | Chống đặt trùng ghế (500–1000 VUs, 4 chiến lược) | Double-bookings / p95 / RPS | `[TBD]` | `[TBD]` | `0 double-bookings` | `loadtests/01-double-booking.js` |
| 2 | Redis Cache-Aside + chống Stampede | p95 / RPS / Hit rate / Coalesced | `[TBD]` | `[TBD]` | `[TBD]` | `loadtests/02-redis-cache-aside.js` |
| 3 | RabbitMQ Async sau thanh toán (QR + Email) | Payment API p95 & p99 | `[TBD]` | `[TBD]` | `[TBD]` | `loadtests/03-queue-sync-vs-async.js` |
| 4 | Tìm kiếm trên >= 100k phim (LIKE vs FTS/pg_trgm vs ES) | Query latency p95 / Execution Time | `[TBD]` | `[TBD]` | `[TBD]` | `loadtests/04-search-like-vs-fts.js` |
| 5 | Tối ưu DB (Index, N+1, Compiled Query, Keyset vs Offset) | `EXPLAIN ANALYZE` / p95 | `[TBD]` | `[TBD]` | `[TBD]` | `loadtests/05-db-pagination-offset-vs-keyset.js` |
| 6 | SignalR + Redis Backplane (2 instances sau Nginx) | Broadcast latency p95 / Concurrent conns | `[TBD]` | `[TBD]` | `[TBD]` | `loadtests/06-signalr-backplane.js` |
| 7 | Rate Limiter & Idempotency Key (retry 10 lần) | Duplicate orders / HTTP 429 | `[TBD]` | `[TBD]` | `0 duplicate orders` | `loadtests/07-idempotency-and-ratelimit.js` |
| 8 | Output Caching & Brotli/Gzip Compression | Payload bytes / TTFB | `[TBD]` | `[TBD]` | `[TBD]` | `loadtests/08-output-cache-compression.js` |

---

## Chi tiết từng kịch bản & Lệnh tái hiện

### 1. Chống đặt trùng ghế (Double-Booking Prevention — 4 chiến lược)
- **Vấn đề:** 500–1000 khách cùng bấm giữ **cùng 1 ghế** trong 1 giây → nếu chỉ `SELECT` rồi `UPDATE`, nhiều giao dịch cùng đọc trạng thái `Available` và ghi đè nhau gây bán trùng ghế.
- **Giải pháp:** Cài đặt Strategy Pattern (`ISeatHoldStrategy`) với 4 cơ chế chọn qua header `X-Lock-Strategy`: `OptimisticConcurrency` (`xmin`), `PessimisticLock` (`ORDER BY id FOR UPDATE`), `UniqueConstraint` (`active_seat_holds` PK SQLSTATE `23505`), `RedisDistributedLock` (`SET NX PX` + Lua unlock).
- **Lệnh chạy (chạy app với `RateLimiting__Enabled=false`):**
  ```powershell
  k6 run -e BASE_URL=http://localhost:5000 -e STRATEGY=OptimisticConcurrency -e VUS=500 loadtests/01-double-booking.js
  k6 run -e BASE_URL=http://localhost:5000 -e STRATEGY=PessimisticLock -e VUS=500 loadtests/01-double-booking.js
  k6 run -e BASE_URL=http://localhost:5000 -e STRATEGY=UniqueConstraint -e VUS=500 loadtests/01-double-booking.js
  k6 run -e BASE_URL=http://localhost:5000 -e STRATEGY=RedisDistributedLock -e VUS=500 loadtests/01-double-booking.js
  ```
- **Kết quả đo:**
  | Chiến lược | VUs | Thắng (`200`) | Conflict (`409`) | Lỗi khác | p95 (ms) | RPS |
  | :--- | :-: | :-: | :-: | :-: | :-: | :-: |
  | `OptimisticConcurrency` (`xmin`) | 500 | `[TBD]` | `[TBD]` | `[TBD]` | `[TBD]` | `[TBD]` |
  | `PessimisticLock` (`FOR UPDATE`) | 500 | `[TBD]` | `[TBD]` | `[TBD]` | `[TBD]` | `[TBD]` |
  | `UniqueConstraint` (`23505`) | 500 | `[TBD]` | `[TBD]` | `[TBD]` | `[TBD]` | `[TBD]` |
  | `RedisDistributedLock` (`SET NX`) | 500 | `[TBD]` | `[TBD]` | `[TBD]` | `[TBD]` | `[TBD]` |

### 2. Redis Cache-Aside + Chống Cache Stampede
- **Vấn đề:** Danh sách phim & lịch chiếu chiếm >85% lượng đọc; khi key hết hạn, hàng trăm request đổ thẳng xuống PostgreSQL (thundering herd).
- **Giải pháp:** `RedisCacheAsideService` với `SemaphoreSlim` single-flight per key + TTL jitter +/-10% + O(1) versioned namespace invalidation.
- **Lệnh chạy:**
  ```powershell
  # TRƯỚC (Bypass cache)
  k6 run -e BASE_URL=http://localhost:5000 -e BYPASS_CACHE=true loadtests/02-redis-cache-aside.js
  # SAU (Redis Cache-Aside)
  k6 run -e BASE_URL=http://localhost:5000 -e BYPASS_CACHE=false loadtests/02-redis-cache-aside.js
  ```
- **Kết quả đo:** TRƯỚC `p95=[TBD] ms, RPS=[TBD]` | SAU `p95=[TBD] ms, RPS=[TBD], HitRate=[TBD]%, Coalesced=[TBD]` | Cải thiện: `[TBD]%`.

### 3. Message Queue (RabbitMQ) cho tác vụ sau thanh toán (QR + Email + SignalR)
- **Vấn đề:** Tạo mã QR, upload Cloudinary và gọi HTTP Email API đồng bộ trong request thanh toán làm đội p95/p99 và làm hỏng thanh toán nếu dịch vụ email chập chờn.
- **Giải pháp:** Tách sang RabbitMQ (`cinerush.booking.confirmed` + Retry 3 lần + DLQ + Idempotent Consumer).
- **Lệnh chạy (khởi động app với `Email__SimulatedHttpDelayMs=250` mô phỏng độ trễ API email ngoài):**
  ```powershell
  # TRƯỚC (Xử lý đồng bộ trong API thanh toán)
  k6 run -e BASE_URL=http://localhost:5000 -e MODE=sync loadtests/03-queue-sync-vs-async.js
  # SAU (Đẩy RabbitMQ bất đồng bộ)
  k6 run -e BASE_URL=http://localhost:5000 -e MODE=async loadtests/03-queue-sync-vs-async.js
  ```
- **Kết quả đo:** TRƯỚC `p95=[TBD] ms, p99=[TBD] ms` | SAU `p95=[TBD] ms, p99=[TBD] ms` | Cải thiện: `[TBD]%`. *(Độ bền Retry/DLQ đã chứng minh tự động bởi `RabbitMqConsumerTests.PoisonMessage_ExhaustsRetries_RoutesToDeadLetterQueue`.)*

### 4. Tìm kiếm trên >= 100,000 dòng: `ILIKE` vs PostgreSQL FTS/`pg_trgm` GIN vs Elasticsearch (local)
- **Lệnh seed 100k phim & chạy benchmark:**
  ```powershell
  # 1. Seed 100k dòng & lấy EXPLAIN (ANALYZE, BUFFERS)
  Get-Content docs/sql/benchmark-db-queries.sql | docker exec -i cinerush-postgres psql -U cinerush -d cinerush

  # 2. (Tùy chọn) Bật Elasticsearch local & reindex (cần app chạy với Elasticsearch__Url=http://localhost:9200)
  docker compose -f docker-compose.observability.yml --profile bench up -d elasticsearch

  # 3. Chạy k6 so sánh 3 chế độ
  k6 run -e BASE_URL=http://localhost:5000 -e MODE=NaiveLike loadtests/04-search-like-vs-fts.js
  k6 run -e BASE_URL=http://localhost:5000 -e MODE=FtsTrgm loadtests/04-search-like-vs-fts.js
  k6 run -e BASE_URL=http://localhost:5000 -e MODE=Elasticsearch loadtests/04-search-like-vs-fts.js
  ```
- **Kết quả đo:** `NaiveLike p95=[TBD] ms` | `Postgres FTS+pg_trgm p95=[TBD] ms` | `Elasticsearch local p95=[TBD] ms`.

### 5. Tối ưu DB (Composite Index, Không N+1, Compiled Query, Keyset vs Offset Pagination)
- **Lệnh chạy (trên tập 100k phim):**
  ```powershell
  k6 run -e BASE_URL=http://localhost:5000 -e MODE=offset -e PAGE=2000 loadtests/05-db-pagination-offset-vs-keyset.js
  k6 run -e BASE_URL=http://localhost:5000 -e MODE=keyset loadtests/05-db-pagination-offset-vs-keyset.js
  ```
- **Kết quả đo (`EXPLAIN ANALYZE` + k6):**
  - Offset `PAGE=2000`: `Execution Time=[TBD] ms, k6 p95=[TBD] ms`
  - Keyset Cursor Seek: `Execution Time=[TBD] ms, k6 p95=[TBD] ms` → Cải thiện: `[TBD]%`.

### 6. SignalR + Redis Backplane (2 instances sau Nginx)
- **Lệnh chạy:**
  ```powershell
  docker compose -f docker-compose.yml -f docker-compose.scale.yml up -d --build
  k6 run -e BASE_URL=http://localhost:8088 -e WS_URL=ws://localhost:8088 -e VUS=100 loadtests/06-signalr-backplane.js
  ```
- **Kết quả đo:** Concurrent connections=`[TBD]`, `signalr_broadcast_latency_ms p95=[TBD] ms`.

### 7. Rate Limiting & Idempotency Key (Retry 10 lần)
- **Lệnh chạy (bật `RateLimiting__Enabled=true`):**
  ```powershell
  k6 run -e BASE_URL=http://localhost:5000 loadtests/07-idempotency-and-ratelimit.js
  ```
- **Kết quả đo:** 10 retries cùng `Idempotency-Key` → **1 booking duy nhất, 9 response có `X-Idempotency-Replayed: true`**; burst vượt ngưỡng trả `429 Too Many Requests` (`RATE_LIMIT_EXCEEDED`). *(Đã pass tự động trong `BookingConcurrencyAndIdempotencyTests`.)*

### 8. Output Caching & Response Compression (Brotli / Gzip)
- **Lệnh chạy:**
  ```powershell
  k6 run -e BASE_URL=http://localhost:5000 -e OPTIMIZED=false loadtests/08-output-cache-compression.js
  k6 run -e BASE_URL=http://localhost:5000 -e OPTIMIZED=true loadtests/08-output-cache-compression.js
  ```
- **Kết quả đo:** TRƯỚC `Payload=[TBD] bytes, TTFB p95=[TBD] ms` | SAU `Payload=[TBD] bytes, TTFB p95=[TBD] ms` | Giảm payload: `[TBD]%`, Giảm TTFB: `[TBD]%`.

---

## Phần II: Live Production Safe Benchmarks (`https://cinerush-web.onrender.com`)

> Chạy bằng script an toàn `./loadtests/run-prod-benchmarks.ps1 -IncludeWriteVerify` (8–10 VUs, không DDoS Render Free và tự dọn booking test sau khi chạy).

| Production Probe | p50 | p95 | RPS | Notes |
| :--- | :---: | :---: | :---: | :--- |
| Warm-up `/health/ready` (Cold vs Warm) | `[TBD]` | `[TBD]` | - | First vs Warm |
| Catalog `cache_before` (DB Supabase/Aiven trực tiếp) | `[TBD]` | `[TBD]` | `[TBD]` | `X-Cache-Bypass: true` |
| Catalog `cache_after` (Redis + OutputCache) | `[TBD]` | `[TBD]` | `[TBD]` | `% cải thiện: [TBD]%` |
| Transfer `compress_off` vs `compress_on` (Brotli/Gzip) | `[TBD]` | `[TBD]` | `[TBD]` | `Bytes: [TBD] -> [TBD]` |
| Search `NaiveLike` vs `FtsTrgm` | `[TBD]` | `[TBD]` | `[TBD]` | Live PostgreSQL |
| `write_verify` (10 VUs + 5x Idempotency) | `[TBD]` | `[TBD]` | - | `Wins=1, Conflicts=9, 0 dupes` |
