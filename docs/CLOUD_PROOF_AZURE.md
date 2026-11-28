# Phase 10: Cloud Proof trên Azure với Bicep IaC (Triển khai → Chụp bằng chứng → Teardown 0 đồng)

> [!CAUTION]
> **Bắt buộc kiểm tra trước khi tạo tài nguyên:** Hãy kiểm tra điều kiện gói miễn phí / tín dụng hiện tại trên trang chính thức của Microsoft Azure trước khi chạy bất kỳ lệnh nào:
> - **Azure for Students** (sinh viên UEH dùng email `.edu.vn` thường có tín dụng \$100 không cần thẻ tín dụng — kiểm tra lại chính sách hiện tại tại [azure.microsoft.com/free/students](https://azure.microsoft.com/en-us/free/students/)).
> - **Azure Free Account** (kiểm tra hạn mức 12 tháng free + credit 30 ngày tại [azure.microsoft.com/free](https://azure.microsoft.com/en-us/free/)).
> - Sau khi chụp đủ ảnh bằng chứng, **bắt buộc chạy script teardown xóa sạch Resource Group ngay trong ngày** để đảm bảo chi phí = **0 đồng**.

---

## 1. Kiến trúc Cloud Proof (`deploy/azure/main.bicep`)

Bản triển khai thứ hai dùng **Infrastructure as Code (Azure Bicep)** khởi tạo toàn bộ hạ tầng doanh nghiệp trong 1 Resource Group cô lập (`rg-cinerush-proof`):
- **Azure Container Registry (ACR Basic):** lưu Docker image `cinerush-web:proof` được build trực tiếp trên cloud qua `az acr build`.
- **Azure Database for PostgreSQL Flexible Server (PostgreSQL 16, Burstable `Standard_B1ms`):** tự bật extension `PG_TRGM` cho tìm kiếm mờ + ép TLS (`SSL Mode=Require`).
- **Azure Container Apps (`ca-cinerush-web`) + Log Analytics Workspace:**
  - Chạy đúng `Dockerfile` multi-stage non-root của CineRush.
  - Ingress HTTPS tự động (`allowInsecure: false`).
  - Liveness Probe (`/health/live`) & Readiness Probe (`/health/ready`).
  - Autoscaling `minReplicas: 0` → `maxReplicas: 2` theo HTTP concurrency!

---

## 2. Quy trình chạy (3 bước)

### Bước 1: Cài & đăng nhập Azure CLI
```powershell
az --version
az login
az account list -o table
```
*(Đảm bảo chọn đúng subscription Azure for Students / Free Trial bằng `az account set --subscription "<Subscription Name>"`.)*

### Bước 2: Deploy toàn bộ hạ tầng + Build image + Chạy App bằng 1 lệnh
```powershell
cd D:\CineRush
./deploy/azure/deploy-cloud-proof.ps1
```
Script sẽ:
1. Hỏi xác nhận `YES` (nhắc kiểm tra gói free/credit).
2. Tạo Resource Group `rg-cinerush-proof` tại `southeastasia` (Singapore).
3. Chạy `deploy/azure/main.bicep` tạo ACR + Log Analytics + Container Apps Environment + PostgreSQL 16 Flexible Server.
4. Chạy `az acr build` build `Dockerfile` ngay trên Azure.
5. Cập nhật Container App chạy image vừa build, tự chạy EF Core Migrations + Dev Seed và in ra link `https://ca-cinerush-web.<region>.azurecontainerapps.io`.

### Bước 3: Kiểm chứng, chụp 5 ảnh bằng chứng & Teardown ngay
Mở trình duyệt / terminal kiểm chứng:
- `GET https://<app-url>/health/ready` → `"status": "Healthy"` (PostgreSQL Azure Flexible Server).
- `GET https://<app-url>/swagger` → Swagger UI v1 sống trên HTTPS Azure.
- `GET https://<app-url>/Movies` → giao diện MVC + dữ liệu phim seed từ Azure PostgreSQL.

**5 ảnh bằng chứng nên lưu vào `docs/evidence/azure/`:**
1. Azure Portal → **Resource Group `rg-cinerush-proof`** hiển thị đủ 5 tài nguyên tạo bởi Bicep.
2. Azure Portal → **Container App `ca-cinerush-web`** (Revisions, HTTPS URL, Scale 0–2, Health Probes).
3. Azure Portal → **PostgreSQL Flexible Server** (PostgreSQL 16, `azure.extensions = PG_TRGM`).
4. Trình duyệt mở `https://<app-url>/health/ready` và `https://<app-url>/Movies`.
5. Terminal chạy `teardown-cloud-proof.ps1` in dòng **`VERIFIED: Resource Group 'rg-cinerush-proof' has been completely deleted`**!

### Bước 4: Teardown dọn sạch 100% tài nguyên (BẮT BUỘC)
```powershell
./deploy/azure/teardown-cloud-proof.ps1
```
Kiểm tra lại thêm 1 lần trên **Azure Portal → Resource Groups** xác nhận `rg-cinerush-proof` đã biến mất hoàn toàn để đảm bảo **0 đồng chi phí phát sinh**.
