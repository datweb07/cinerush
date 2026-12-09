# CineRush - CV Bullets & Bộ Câu Hỏi Phỏng Vấn Backend (.NET)

---

## Phần A: Mẫu Gạch Đầu Dòng CV (Đã điền 100% số liệu đo thật)

> [!TIP]
> Toàn bộ con số bên dưới khớp chính xác với [`docs/PERFORMANCE.md`](./PERFORMANCE.md) và file raw JSON tại `loadtests/results/`.

- **Architected** *CineRush*, a high-concurrency cinema ticket booking system using **ASP.NET Core (.NET 10 LTS)**, **Clean Architecture**, **PostgreSQL**, **Valkey/Redis**, **RabbitMQ**, and **SignalR**, deployed to live cloud (**Render Free** + **Azure Bicep IaC**) with **GitHub Actions CI/CD**, **OpenTelemetry/Prometheus**, and **47 automated tests** (**26 unit + 21 Testcontainers integration tests**).
- **Eliminated seat double-booking & duplicate orders** by implementing and benchmarking 4 concurrency strategies (**PostgreSQL `xmin`**, **`SELECT ... FOR UPDATE` with lock ordering**, **Unique Constraint `23505`**, and **Redis `SET NX` + Lua unlock**) plus **Stripe-style `Idempotency-Key`** and **Rate Limiting (`429`)** - verified with **0 double-bookings** across Testcontainers, 500-VU local contention (Redis lock cut DB pool errors by **72%**), and live production (**10 VUs + 5× retries → 1 booking, 0 duplicates**).
- **Cut live production catalog p95 latency by 69.0%** (`884 ms → 274 ms`, **2.3× RPS**) and **local p95 by 63.1%** (`1245 ms → 460 ms`, **3.0× RPS**) via **Redis Cache-Aside** (single-flight stampede protection, O(1) versioned invalidation), **Output Caching**, and **Brotli/Gzip compression** (**-41.0% wire transfer bytes**, **-61.4% TTFB p95**).
- **Accelerated 100,000-row PostgreSQL queries by >99%** using **generated `tsvector` + `pg_trgm` GIN indexes** (`61.4 ms → 0.39 ms` FTS, `-71.9%` HTTP p95 / `3.2×` RPS) and **Keyset Cursor Pagination** (`34.1 ms → 0.16 ms` at `OFFSET 25,000`, `388×` fewer buffer reads).
- **Reduced post-checkout payment p95 latency by 79.2%** (`468 ms → 98 ms`, `-82.3%` p50) by offloading **QR e-ticket generation (`QRCoder` + Cloudinary)** and **HTTP Email API** to a durable **RabbitMQ** consumer with **exponential retry, Dead-Letter Queue (DLQ), and idempotent `processed_messages` deduplication**.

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


---

## Phần C: Câu Hỏi Phỏng Vấn Mở Rộng (Productization, Loyalty, POS & Operations)

21. **Làm sao đảm bảo tính năng Đổi điểm thưởng (Loyalty Redemption) không bao giờ bị trừ âm số dư khi người dùng bấm đúp hoặc gửi 5 request đồng thời?**
    - *Trả lời:* Khóa bản ghi `users` bằng `SELECT * FROM users WHERE id = {0} FOR UPDATE` trong transaction PostgreSQL, kết hợp filtered unique index `(user_id, idempotency_key) WHERE idempotency_key IS NOT NULL` trên `loyalty_transactions`. Đã chứng minh bằng Testcontainers concurrency test (5 request đồng thời cho user 100 điểm → đúng 1 thành công, 4 thất bại, số dư = `0`).
22. **Tại sao POS bán vé tại quầy của Staff nên dùng chung `ISeatHoldStrategy` và `IBookingService` thay vì viết luồng riêng?**
    - *Trả lời:* Vì khách online và khách tại quầy mua trên cùng một sơ đồ ghế. Dùng chung pipeline đảm bảo cùng cơ chế chống double-booking, broadcast SignalR tức thì cho khách đang chọn ghế online, và tạo vé QR + ghi nhận doanh thu đồng nhất.
23. **Làm sao thiết kế tính năng Peek/Replay Dead-Letter Queue (DLQ) trên RabbitMQ an toàn không làm mất tin nhắn?**
    - *Trả lời:* Khi Peek dùng `BasicGetAsync(..., autoAck: false)` rồi `BasicNackAsync(..., requeue: true)` để không tiêu hủy bản tin; khi Replay thì publish lại vào exchange chính với `x-retry-count = 0` trước rồi mới `BasicAckAsync` bản tin trên DLQ.
24. **Trên Render Free (hay sleep/cold start), làm sao đảm bảo job nhắc lịch chiếu trước 2 giờ không bị gửi lặp email khi server khởi động lại?**
    - *Trả lời:* Không lưu trạng thái trong RAM. Mỗi lần chạy, `CinemaMaintenanceHostedService` kiểm tra bảng `notifications` xem đã có bản ghi `(UserId, Type="ShowtimeReminder2h", LinkUrl)` chưa trước khi tạo thông báo và gửi email HTML qua Resend/Brevo HTTP API.


---

## Phần D: Cập Nhật Gạch Đầu Dòng CV & Câu Hỏi Phỏng Vấn Mới (3D WebGL, Wallet Ledger, Pricing & Privacy)

### Gạch đầu dòng CV bổ sung (100% số liệu đo thật)
- **Built a lazy-loaded 3D Auditorium & "View from Seat" (POV) preview** using **Three.js (`InstancedMesh`)** + TypeScript (`SeatStore`) shared with SignalR realtime updates: kept the 3D chunk at **141.4 KB gzip** (`0 B` loaded for 2D users), backed by `GET /api/v1/showtimes/{id}/room-layout` (Redis cache-aside + `ETag`/`304`), fixed-FOV (`48°`) parabolic camera transitions, and automatic 2D fallback (`9/9` Vitest unit tests + Playwright SwiftShader smoke test).
- **Engineered end-to-end cinema commerce & operations** with **140 automated tests** (**72 .NET unit + 59 Testcontainers integration + 9 Vitest**): configurable `TicketCategory` / `SeatSurchargeRule` / flat-rate `PricingRule` with immutable `PriceBreakdownJson` snapshots, append-only **CineRush Wallet** (`SELECT ... FOR UPDATE` verified by 10-way concurrent debit test with **0 double-spends**), zero-dependency `%PDF-1.4` VAT invoices, idempotent RabbitMQ bulk showtime cancellation, POS cash-shift reconciliation, and **Decree 13/2023/ND-CP** personal data export & account anonymization.

### Câu hỏi phỏng vấn bổ sung
23. **Làm sao tích hợp phòng chiếu 3D (Three.js) mà không làm chậm trang 2D và không phá vỡ tính đúng đắn của sơ đồ ghế realtime?**
    - *Trả lời:* Tách Three.js thành bundle ESM lazy-load riêng (`141.4 KB gzip`), chỉ `import()` khi người dùng bật chế độ 3D. Trạng thái ghế có 1 nguồn sự thật duy nhất (`SeatStore` TypeScript); cả DOM 2D và 3D `InstancedMesh` cùng subscribe. Hình học phòng tĩnh tách sang `/room-layout` (cache mạnh bằng Redis + `ETag`), còn trạng thái ghế live giữ nguyên luồng `/seats` + SignalR.
24. **Tại sao POV "xem thử từ ghế" phải giữ FOV cố định (48°) cho mọi ghế thay vì tự co giãn cho vừa màn hình?**
    - *Trả lời:* Nếu tự co giãn FOV thì hàng A (rất gần) và hàng F (xa) nhìn sẽ có kích thước màn hình giống nhau, làm mất ý nghĩa so sánh góc nhìn thực tế. Giữ FOV cố định kết hợp vị trí mắt chuẩn (`~1.1 m` trên bậc sàn `riser`) giúp khách cảm nhận đúng độ lớn màn hình, góc ngửa cổ và độ lệch trái-phải.
25. **Vì sao xóa tài khoản theo Nghị định 13/2023/NĐ-CP phải dùng kỹ thuật ẩn danh (anonymize) thay vì `DELETE CASCADE`?**
    - *Trả lời:* Luật kế toán/thuế yêu cầu lưu giữ chứng từ giao dịch (`bookings`, `payments`, `invoice_requests`, `wallet_ledger_entries`). Ẩn danh xóa sạch PII (`FullName`, `Email`, `PhoneNumber`, `DateOfBirth`, `AvatarUrl`), khóa tài khoản vĩnh viễn và thu hồi toàn bộ refresh token, vừa bảo vệ quyền riêng tư vừa đảm bảo toàn vẹn sổ cái tài chính.
