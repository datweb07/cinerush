# CineRush — CV Bullets & Bộ Câu Hỏi Phỏng Vấn Backend (.NET)

---

## Phần A: Mẫu 5 Gạch Đầu Dòng CV (Hành động + Công nghệ + Số liệu đo thật)

> [!CAUTION]
> **QUAN TRỌNG:** Thay toàn bộ các ô `[TBD]` bên dưới bằng **số liệu thật** sau khi bạn tự chạy bộ k6 + `EXPLAIN ANALYZE` trong [docs/PERFORMANCE.md](./PERFORMANCE.md). Nhà tuyển dụng sẽ hỏi *"Bạn đo con số này bằng kịch bản nào?"* — chỉ ghi con số bạn tự chạy và tái hiện được!

- **Architected** *CineRush*, a high-concurrency cinema ticket booking system using **ASP.NET Core (.NET 10 LTS)**, **Clean Architecture**, **PostgreSQL (EF Core)**, **Valkey/Redis**, **RabbitMQ**, and **SignalR**, deployed on free-tier Docker cloud with **GitHub Actions CI/CD** and **Testcontainers** integration tests (**21+ automated tests**).
- **Eliminated seat double-booking** under `[TBD]` concurrent requests by implementing and benchmarking 4 concurrency strategies (**PostgreSQL `xmin` Optimistic Concurrency**, **`SELECT ... FOR UPDATE` with lock ordering**, **Unique Constraint `23505`**, and **Redis `SET NX` + Lua atomic unlock**), achieving **0 double-bookings** at `[TBD] ms` p95 latency.
- **Reduced catalog read latency by `[TBD]%`** (p95 from `[TBD] ms` to `[TBD] ms`, `[TBD]%` cache hit rate) by implementing **Redis Cache-Aside** with single-flight **stampede protection**, **O(1) versioned namespace invalidation**, **Output Caching**, and **Brotli/Gzip compression** (cutting payload size by `[TBD]%`).
- **Accelerated deep-page & search queries on 100,000+ movies by `[TBD]%`** using **PostgreSQL generated `tsvector` + `pg_trgm` GIN indexes**, **Keyset (Cursor) Pagination**, and **EF Core Compiled Queries**, benchmarked empirically against `ILIKE`, `OFFSET`, and local **Elasticsearch**.
- **Cut post-checkout payment p95 latency by `[TBD]%`** (from `[TBD] ms` to `[TBD] ms`) by offloading **QR e-ticket generation (`QRCoder` + Cloudinary)** and **HTTP Email API (Resend/Brevo)** to a durable **RabbitMQ** in-process consumer (`BackgroundService`) with **exponential retry, Dead-Letter Queue (DLQ), and idempotent `processed_messages` deduplication**, plus **Stripe-style `Idempotency-Key`** preventing duplicate orders across 10x retries.

---

## Phần B: 20 Câu Hỏi Phỏng Vấn Cốt Lõi & Gợi Ý Trả Lời

### 1. Kiến trúc & Clean Architecture
1. **Tại sao chọn Modular Monolith (Clean Architecture) thay vì Microservices cho CineRush?**
   - *Trả lời:* Bài toán đặt vé có ràng buộc transactional chặt (ghế + booking + payment + voucher) và ngân sách hạ tầng \$0 (Render Free không có worker/mesh miễn phí). Modular Monolith giữ độ trễ nội bộ thấp, giao dịch ACID đơn giản, nhưng tách sạch port/interface ở `Application` nên có thể tách Worker hoặc Booking Service sau này mà không viết lại domain.
2. **Làm sao `CineRush.Domain` dùng được `tsvector` của PostgreSQL mà không tham chiếu `Npgsql`?**
   - *Trả lời:* Dùng **EF Core Shadow Property** (`builder.Property<NpgsqlTsVector>("SearchVector").HasComputedColumnSql(..., stored: true)`) khai báo ở `Infrastructure`, giữ `Domain` 100% thuần C#.

### 2. Auth, Security & API Design
3. **Vì sao dùng cả Cookie (`HttpOnly`) lẫn JWT Bearer?**
   - *Trả lời:* Razor MVC + TypeScript trên trình duyệt dùng Cookie `HttpOnly` + `SameSite=Lax` + AntiForgery CSRF (tránh lộ JWT qua XSS ở `localStorage`), còn Swagger/Mobile/k6/SignalR dùng JWT Bearer. `PolicyScheme` (`CineRush.SmartAuth`) tự phân luồng theo header `Authorization: Bearer`, đồng thời đảm bảo `/api/*` luôn trả `401/403 ProblemDetails` thay vì redirect HTML.
4. **Refresh Token Rotation & Reuse Detection hoạt động thế nào?**
   - *Trả lời:* Refresh token gốc trả 1 lần, DB chỉ lưu **SHA-256 hash**. Mỗi lần `/refresh`, token cũ bị revoke (`replaced_by_token_hash`) và sinh cặp mới. Nếu 1 token **đã revoke** bị gửi lại (dấu hiệu bị đánh cắp & replay), hệ thống lập tức thu hồi **toàn bộ refresh token đang hoạt động của user đó** và trả `401 AUTH_REFRESH_TOKEN_REUSE_DETECTED`.
5. **Tại sao refresh token dùng SHA-256 được, còn mật khẩu bắt buộc phải dùng PBKDF2/Argon2/bcrypt?**
   - *Trả lời:* Refresh token có entropy 512-bit (64 random bytes) nên không thể brute-force bằng rainbow table; SHA-256 đủ an toàn và nhanh. Mật khẩu người dùng có entropy thấp nên cần thuật toán chậm có salt (ASP.NET Core Identity dùng PBKDF2-HMAC-SHA512).

### 3. Concurrency, Double-Booking & Idempotency
6. **So sánh 4 chiến lược chống double-booking bạn đã cài đặt?**
   - *Trả lời:* `OptimisticConcurrency` (`xmin`) không giữ DB lock lâu, throughput tốt nhất cho đa số tình huống; `PessimisticLock` (`ORDER BY id FOR UPDATE`) tuần tự hóa hot row tốt nhưng giữ DB connection lâu khi tranh chấp nặng; `UniqueConstraint` (`active_seat_holds` PK `23505`) đảm bảo tuyệt đối ở mức B-Tree nhưng tốn thêm bảng phụ; `RedisDistributedLock` (`SET NX PX` + Lua unlock) giảm tải DB nhưng thêm network hop và vẫn phải ghi PostgreSQL vì Redis free không bền vững.
7. **Tại sao phải `ORDER BY id` trước khi `SELECT ... FOR UPDATE` hoặc acquire Redis lock nhiều ghế?**
   - *Trả lời:* Tránh **circular deadlock**: nếu User A khóa `[A1 → A2]` còn User B khóa `[A2 → A1]` cùng lúc sẽ deadlock. Khóa theo thứ tự tổng quát (`OrderBy(id)`) loại bỏ hoàn toàn vòng chờ.
8. **Vì sao nhả Redis Lock bắt buộc phải dùng Lua script thay vì `DEL`?**
   - *Trả lời:* Nếu request A bị GC pause quá TTL 5 giây, lock hết hạn và request B đã lấy được lock. Nếu A tỉnh dậy gọi `DEL` thẳng sẽ **xóa nhầm lock của B**. Lua script chạy nguyên tử trên Redis: chỉ `DEL` khi `GET key == myLockToken`.
9. **Thiết kế `Idempotency-Key` của bạn xử lý thế nào nếu 2 request giống hệt nhau đến cùng mili-giây?**
   - *Trả lời:* Chèn bản ghi sentinel (`ResponseStatus = 0`) vào `idempotency_records` (PK là `{userId}:{key}`). Request thứ 2 đụng `23505`, chờ ngắn rồi đọc lại kết quả cache (`X-Idempotency-Replayed: true`) hoặc nhận `409 IDEMPOTENCY_IN_PROGRESS`. Nếu dùng cùng key nhưng payload hash khác → trả `422 Unprocessable Entity`.

### 4. SignalR & Cold Start
10. **Vì sao dùng SignalR chứ không dùng WebRTC?**
    - *Trả lời:* Sơ đồ ghế là server-to-client fan-out 1-N (không phải P2P audio/video), SignalR tối ưu cho nhóm suất chiếu (`Groups`) và tự fallback transport.
11. **Vì sao scale 2 instance SignalR cần cả Redis Backplane lẫn Sticky Session (`ip_hash`)?**
    - *Trả lời:* Sticky Session đảm bảo bước HTTP `negotiate` và kết nối WebSocket đi vào cùng 1 server; Redis Backplane đồng bộ sự kiện `SendAsync` giữa `web-1` và `web-2` qua Pub/Sub.
12. **Render Free ngủ sau 15 phút: làm sao ghế giữ 8 phút không bị "treo vĩnh viễn"?**
    - *Trả lời:* Kết hợp 2 lớp: (1) **Lazy expiry check** dựa vào cột bền vững `hold_expires_at` trong PostgreSQL mỗi khi đọc/giữ ghế, và (2) `SeatHoldSweeperHostedService` chạy catch-up sau 2 giây kể từ lúc app thức dậy + mỗi 15 giây để dọn DB và broadcast SignalR.

### 5. Caching, Search & Database Optimization
13. **Cache Stampede là gì và bạn xử lý thế nào?**
    - *Trả lời:* Khi 1 hot key hết hạn, hàng trăm request đồng thời miss cache và đâm thẳng vào DB. CineRush dùng `SemaphoreSlim` theo key (single-flight + double-checked locking) để chỉ 1 request xuống DB, kèm TTL jitter +/-10%.
14. **Tại sao dùng O(1) Namespace Version (`INCR cinerush:ver:movies`) thay vì `KEYS *`?**
    - *Trả lời:* Redis chạy single-threaded; `KEYS` là O(N) làm treo mọi request khác. Tăng version key là O(1), key cũ tự hết hạn theo TTL/LRU.
15. **Keyset (Cursor) Pagination khác gì Offset Pagination?**
    - *Trả lời:* `OFFSET 50000 LIMIT 12` buộc PostgreSQL quét và vứt bỏ 50,000 dòng (O(N)). Keyset seek `(release_date, id) < (@d, @id) LIMIT 12` nhảy thẳng trên composite index `(status, release_date DESC, id DESC)` trong O(log N). Nhược điểm: không nhảy thẳng đến "Trang 17" bất kỳ.
16. **Khi nào nên dùng Elasticsearch thay cho PostgreSQL FTS + `pg_trgm`?**
    - *Trả lời:* Khi dữ liệu hàng triệu–tỷ document cần sharding ngang, cần BM25 boosting/synonym/multi-language/faceted aggregation phức tạp hoặc cần tách tải search ra khỏi OLTP DB. Dưới 100k phim, Postgres FTS+`pg_trgm` rẻ, ACID, không cần đồng bộ 2 hệ thống.

### 6. RabbitMQ, Cloud & Observability
17. **Làm sao đảm bảo Consumer RabbitMQ là Idempotent khi gặp redelivery?**
    - *Trả lời:* Lưu `MessageId` vào bảng `processed_messages (message_id PK)` trong **cùng transaction** cập nhật QR lên bảng `tickets`. Nếu message bị giao lại sau crash/cold start, kiểm tra tồn tại hoặc bắt `23505` và bỏ qua an toàn.
18. **Tại sao phải dùng Email HTTP API (Resend/Brevo) và tắt `Max Auto Prepare=0` khi deploy lên Render + Supabase?**
    - *Trả lời:* Render chặn cổng SMTP 25/465/587 nên bắt buộc dùng HTTP API. Supabase Transaction Pooler (Supavisor cổng 6543) tái sử dụng kết nối giữa nhiều client theo từng transaction nên prepared statements theo session của Npgsql sẽ gây lỗi `42P05` nếu không tắt `Max Auto Prepare=0`.
19. **Phân biệt `/health/live` và `/health/ready`?**
    - *Trả lời:* `/health/live` chỉ kiểm tra tiến trình còn sống (không query DB để tránh restart loop khi DB chập chờn); `/health/ready` kiểm tra phụ thuộc (PostgreSQL) để load balancer biết khi nào sẵn sàng nhận traffic.
20. **Làm sao truy vết 1 lỗi thanh toán từ frontend đến SQL và log?**
    - *Trả lời:* `CorrelationIdMiddleware` gắn `X-Correlation-ID` vào `HttpContext.TraceIdentifier` (trả về trong `ProblemDetails.traceId`), response header và Serilog `LogContext`, đồng thời OpenTelemetry xuất metrics/traces sang Prometheus & Grafana.
