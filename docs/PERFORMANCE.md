# CineRush — Metrics Ledger (Bằng chứng Hiệu năng)

> [!IMPORTANT]
> **Quy tắc trung thực số liệu:** Mọi con số trong tài liệu này **bắt buộc** đến từ lần chạy benchmark thật (k6 / PostgreSQL `EXPLAIN ANALYZE`). Tuyệt đối không ước lượng hay điền số giả. Các mục chưa chạy được đánh dấu rõ là `TBD (chưa chạy benchmark)`.

## Môi trường đo chuẩn

- **Hardware:** `TBD`
- **OS / Runtime:** `TBD (.NET 10.0, Docker Engine)`
- **Database / Cache / Queue:** `PostgreSQL 16`, `Valkey 8`, `RabbitMQ 4`

---

## Bảng tổng hợp 8 kịch bản benchmark

| # | Kỹ thuật | Chỉ số đo chính | TRƯỚC | SAU | % Cải thiện | Trạng thái |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | Chống đặt trùng ghế (500–1000 concurrent req) | Double bookings / RPS / p95 | `TBD` | `TBD` | `TBD` | Chưa chạy (Phase 3 & 9) |
| 2 | Redis Cache-Aside + chống stampede | p95 / RPS / DB queries / Hit rate | `TBD` | `TBD` | `TBD` | Chưa chạy (Phase 5 & 9) |
| 3 | RabbitMQ Async post-checkout (QR + Email) | Checkout API p95 & p99 | `TBD` | `TBD` | `TBD` | Chưa chạy (Phase 6 & 9) |
| 4 | Search (>= 100k dòng): LIKE vs FTS/pg_trgm vs ES | Query latency p95 | `TBD` | `TBD` | `TBD` | Chưa chạy (Phase 5 & 9) |
| 5 | Tối ưu DB (Index, N+1, Compiled Query, Keyset) | Execution time (`EXPLAIN ANALYZE`) | `TBD` | `TBD` | `TBD` | Chưa chạy (Phase 5 & 9) |
| 6 | SignalR + Redis Backplane (2 instances) | Broadcast latency / Concurrent conns | `TBD` | `TBD` | `TBD` | Chưa chạy (Phase 4 & 9) |
| 7 | Rate Limiter & Idempotency Key (10x retry) | Duplicate orders / 429 behavior | `TBD` | `TBD` | `TBD` | Chưa chạy (Phase 3 & 9) |
| 8 | Output Caching & Response Compression | Payload size / TTFB | `TBD` | `TBD` | `TBD` | Chưa chạy (Phase 5 & 9) |

*(Chi tiết từng kịch bản: vấn đề, giải pháp, lệnh k6 tái hiện, log `EXPLAIN ANALYZE` và biểu đồ sẽ được cập nhật đầy đủ ở các phase tương ứng.)*
