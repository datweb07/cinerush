# Hướng dẫn Deploy CineRush 100% Miễn phí (\$0)

> [!IMPORTANT]
> **Kiểm tra lại hạn mức miễn phí trước khi tạo tài nguyên:** Chính sách free tier của các nhà cung cấp cloud thay đổi thường xuyên. Hãy kiểm tra trang Pricing chính thức của từng dịch vụ (Render, Supabase, Aiven, CloudAMQP, Cloudinary, Resend/Brevo, UptimeRobot) trước khi đăng ký để đảm bảo không phát sinh chi phí.

---

## 1. Kiến trúc triển khai \$0

| Thành phần | Dịch vụ miễn phí đề xuất | Lý do & Lưu ý quan trọng |
| :--- | :--- | :--- |
| **Web App + SignalR + In-Process Consumer** | **Render Free Web Service** (Docker) | Hỗ trợ `Dockerfile` + `render.yaml`, TLS tự động trên `*.onrender.com`. Lưu ý ngủ sau 15 phút không truy cập (~1 phút cold start). |
| **PostgreSQL** | **Supabase Free** hoặc **Aiven Free PostgreSQL** | **KHÔNG dùng Render Free Postgres** (hết hạn & bị xóa sau 30 ngày). Supabase free tự pause sau 7 ngày không có truy vấn (UptimeRobot ping định kỳ giúp giữ ấm). |
| **Redis / Valkey** | **Aiven Free Valkey** hoặc **Render Key Value Free** | Bộ nhớ nhỏ & không bền vững; CineRush đã thiết kế mất cache vẫn fallback về PostgreSQL an toàn. |
| **Message Queue (RabbitMQ)** | **CloudAMQP (Little Lemur Free)** | Hoặc để trống `RabbitMQ__ConnectionString` để chạy chế độ fallback `System.Threading.Channels` in-process. |
| **Ảnh Poster & Mã QR** | **Cloudinary Free** *(đã chốt thay cho Supabase Storage)* | Filesystem của Render là tạm thời (xóa khi restart); Cloudinary lưu bền vững + CDN. |
| **Email** | **Resend Free** hoặc **Brevo Free** (HTTP API) | Render **chặn cổng SMTP (25/465/587)**, bắt buộc gửi qua HTTP API. |
| **Keep-Alive / Monitoring** | **UptimeRobot Free** | Ping `GET https://<app>.onrender.com/health/live` mỗi 5 phút. |

---

## 2. Cấu hình Connection String chuẩn cho Connection Pooler

### A. Supabase PostgreSQL (Transaction Pooler — cổng `6543`)
Khi dùng **Supavisor Transaction Pooler** (cổng `6543`), bạn **BẮT BUỘC** thêm `Max Auto Prepare=0;No Reset On Close=true` để Npgsql không tạo prepared statement bị xung đột giữa các transaction:

```text
Host=aws-0-<region>.pooler.supabase.com;Port=6543;Database=postgres;Username=postgres.<project_ref>;Password=<YOUR_PASSWORD>;SSL Mode=Require;Trust Server Certificate=true;Max Auto Prepare=0;No Reset On Close=true;Maximum Pool Size=10;Minimum Pool Size=0;Connection Idle Lifetime=60
```

*(Nếu dùng **Session Pooler** cổng `5432` hoặc **Aiven Free PostgreSQL**, vẫn nên giữ `SSL Mode=Require;Trust Server Certificate=true;Maximum Pool Size=10` để không vượt giới hạn connection gói free.)*

### B. Aiven Valkey / Render Key Value (Redis)
- Với **Aiven Valkey** (TLS):
  ```text
  <host>:<port>,password=<password>,ssl=True,abortConnect=False
  ```
- Với **Render Key Value** (Internal URL trong cùng region):
  ```text
  red-<id>:6379,abortConnect=False
  ```

### C. CloudAMQP (RabbitMQ)
Copy trực tiếp `AMQPS URL` từ trang chi tiết instance CloudAMQP:
```text
amqps://<user>:<password>@<host>.rmq.cloudamqp.com/<vhost>
```

---

## 3. Các bước Deploy lên Render qua `render.yaml` Blueprint

1. Đẩy toàn bộ code (gồm `Dockerfile` và `render.yaml` ở root) lên GitHub repository của bạn.
2. Đăng nhập [Render Dashboard](https://dashboard.render.com) → **New + → Blueprint** → kết nối repo GitHub `CineRush`.
3. Render tự đọc [render.yaml](../render.yaml) và yêu cầu nhập các biến môi trường `sync: false`:
   - `ConnectionStrings__DefaultConnection` (Supabase/Aiven PostgreSQL)
   - `ConnectionStrings__Redis` (Aiven Valkey / Render Key Value)
   - `RabbitMQ__ConnectionString` (CloudAMQP — hoặc để trống để dùng Channel fallback)
   - `Jwt__SecretKey` (chuỗi ngẫu nhiên >= 32 ký tự — tạo nhanh bằng PowerShell: `[Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Maximum 256 }))`)
   - `Booking__MockWebhookSecret` (chuỗi ngẫu nhiên >= 24 ký tự)
   - `Cloudinary__CloudName`, `Cloudinary__ApiKey`, `Cloudinary__ApiSecret`
   - `Email__Provider` (`Resend` hoặc `Brevo` hoặc `LogOnly`), `Email__ApiKey`, `Email__FromAddress`
4. Bấm **Apply** → Render build `Dockerfile` multi-stage (build TypeScript + .NET 10, chạy non-root, lắng nghe `$PORT`) và health check `/health/live`.
5. Truy cập `https://<your-service>.onrender.com/health/ready` → xác nhận `status: "Healthy"` và `postgres: "Healthy"`.

---

## 4. Kết nối GitHub Actions CI/CD & UptimeRobot

1. **GitHub Actions Deploy Hook (tuỳ chọn):**
   - Trong Render Service → **Settings → Deploy Hook** → copy URL.
   - Trong GitHub Repo → **Settings → Secrets and variables → Actions → New repository secret**:
     - Name: `RENDER_DEPLOY_HOOK_URL`
     - Value: `<Deploy Hook URL>`
   - Từ giờ mỗi khi push lên `main`, CI sẽ chạy: `npm run typecheck & build` → `dotnet test` (Unit + Testcontainers) → `docker build` (verify non-root UID != 0) → trigger deploy Render!
2. **UptimeRobot (giảm Cold Start):**
   - Tạo tài khoản free trên UptimeRobot → **Add New Monitor** → Type: `HTTP(s)` → URL: `https://<your-service>.onrender.com/health/live` → Interval: `5 minutes`.
   - Lưu ý: Dù dịch vụ có ngủ sau 15 phút, CineRush vẫn xử lý chính xác nhờ kiểm tra lười `hold_expires_at`, `SeatHoldSweeperHostedService` quét ngay khi thức dậy, và RabbitMQ tự redeliver message chưa ACK.

---

## 5. Gắn Domain riêng & TLS (nếu bạn có domain)

1. Trong Render Service → **Settings → Custom Domains → Add Custom Domain** (vd `cinerush.yourdomain.com`).
2. Tại nhà quản lý DNS (Cloudflare / Namecheap / Porkbun), tạo bản ghi:
   - `CNAME` `cinerush` → `<your-service>.onrender.com` (nếu dùng Cloudflare, tắt Proxy màu cam sang **DNS Only** trong lúc Render cấp chứng chỉ Let's Encrypt lần đầu).
3. Render tự động cấp và gia hạn chứng chỉ **TLS (HTTPS) miễn phí** qua Let's Encrypt sau 1–5 phút.
