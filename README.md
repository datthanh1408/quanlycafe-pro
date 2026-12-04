# Đạt Mộc Coffee – Hệ Thống Quản Lý Quán Cà Phê 3D

Website quản lý quán cà phê đa kênh (**Khách hàng – Nhân viên POS – Admin**) xây dựng trên **ASP.NET Core 10 MVC**, tích hợp **không gian & đồ uống 3D Three.js WebGL** (kèm chế độ 2D dự phòng), **thanh toán QR tự động SePay Webhook**, **đồng bộ thời gian thực SignalR** và **3 mô hình Học máy ML.NET**.

- **Live Demo (Render):** https://datmoccoffee.onrender.com
- **API Docs (Swagger UI):** https://datmoccoffee.onrender.com/swagger

---

## 1. Giới thiệu & Công nghệ sử dụng

**Mục tiêu:** Số hóa toàn bộ quy trình từ khách xem thực đơn, tùy chỉnh món 3D, đặt bàn theo khung giờ, thanh toán chuyển khoản QR đến nhân viên xử lý đơn tại quầy và chủ quán quản lý tồn kho theo công thức.

| Thành phần | Công nghệ / Thư viện | Vai trò trong dự án |
|---|---|---|
| **Backend & Framework (khung phát triển)** | C# / ASP.NET Core 10 MVC (`net10.0`) | Giao diện MVC theo khu vực (`Customer`, `Staff`, `Admin`) và RESTful API v1 |
| **Cơ sở dữ liệu & ORM (ánh xạ đối tượng)** | EF Core `10.0.*`, SQL Server (Local) / SQLite `10.0.14` (Docker Linux) | Lưu trữ 22 bảng nghiệp vụ, Code-First Migrations, `RowVersion` chống xung đột |
| **Xác thực & API** | ASP.NET Core Identity, JWT Bearer, Swashbuckle `7.2.0` | Phân quyền 3 vai trò (`Admin`, `Staff`, `Customer`), tài liệu API tại `/swagger` |
| **Đồ họa 3D & Giao diện** | Three.js WebGL + `OrbitControls`, Bootstrap `5.3`, Chart.js (tài nguyên cục bộ) | Quán & bàn 3D, ly nước 3D, tự chuyển 2D khi tắt WebGL, biểu đồ doanh thu |
| **Thời gian thực & Học máy** | ASP.NET Core SignalR (`/hubs/order`), `Microsoft.ML 4.0.2` & `Recommender 0.22.2` | Đẩy trạng thái đơn/bàn tức thì; dự báo doanh thu, gợi ý món và chat AI |
| **Thanh toán & Báo cáo** | SePay Webhook, VietQR (`qr.sepay.vn` / `img.vietqr.io`), ClosedXML `0.105.1` | Đối soát chuyển khoản `SEVQR CF...` tự động, xuất báo cáo Excel `.xlsx` |
| **Kiểm thử & Triển khai** | `xUnit 2.9.2`, Docker Multi-stage, Render (`ForwardedHeaders`) | 24 ca Unit Test (kiểm thử đơn vị) & Regression Test; chạy qua HTTPS Proxy |

---

## 2. Cấu trúc dự án & Luồng hoạt động

### Sơ đồ cấu trúc dự án (3 trụ cột: `Database – Backend – Frontend`)

```mermaid
flowchart LR
    Root["quanlycafe-pro"] --> DB["Database/"]
    Root --> BE["Backend/"]
    Root --> FE["Frontend/"]
    Root --> DocTests["docs/ và tests/"]

    DB --> DB1["Context/AppDbContext.cs (22 bảng + Identity)"]
    DB --> DB2["Entities/ và Migrations/"]
    DB --> DB3["Seeding/DbInitializer.cs"]

    BE --> BE1["Controllers/ (Customer, Staff, Admin, Api, Realtime)"]
    BE --> BE2["Services/ (13 Service + ML.NET + SePay)"]
    BE --> BE3["Helpers/, Models/, Realtime/OrderHub.cs, Security/"]

    FE --> FE1["Views/ (Razor Views và Areas Staff, Admin)"]
    FE --> FE2["wwwroot/js/ (three-floorplan, three-drink-customizer, pos-app, realtime-hub)"]
    FE --> FE3["wwwroot/lib/ và images/products/ (22 ảnh JPEG thật)"]

    DocTests --> DT1["docs/ (ERD.md, PERMISSIONS.md, screenshots/)"]
    DocTests --> DT2["tests/CoffeeShop.Tests/ (24 ca kiểm thử xUnit)"]
```

### Luồng hoạt động tổng quát (Đặt món – Đặt bàn – SePay Webhook – Kho)

```mermaid
sequenceDiagram
    actor KH as Khách hàng
    participant UI as Giao diện (Web 3D / 2D)
    participant API as ASP.NET Core 10 + Services
    participant DB as SQL Server / SQLite
    participant SP as SePay & VietinBank
    participant NV as Nhân viên (POS / KDS)

    KH->>UI: Chọn món 3D / Chọn bàn theo giờ (/reservation)
    UI->>API: GET /api/tables/3d (PublicTable3DDto ẩn thông tin khách khác)
    API->>DB: Kiểm tra giờ mở cửa, sức chứa & SemaphoreSlim chống trùng
    KH->>API: POST /checkout (kèm IdempotencyToken) -> Đơn "Chờ xác nhận"
    API-->>KH: Trả QR SePay động (nội dung "SEVQR CFyyMMddNNNN")
    KH->>SP: Quét QR & chuyển khoản tiền thật
    SP->>API: POST /api/webhooks/sepay (Header Authorization: Apikey)
    API->>DB: Khớp mã CF, chống trùng SePayTransactionId, cập nhật Paid
    API-->>KH: SignalR "OrderPaid" -> Đổi sang "Đã thanh toán"
    API-->>NV: SignalR "NewOrderReceived" & "OrderPaid"
    NV->>API: Chuyển trạng thái -> "Đang pha chế"
    API->>DB: Tự động trừ kho nguyên liệu theo Recipe (Transaction)
```

> Sơ đồ thực thể quan hệ chi tiết 22 bảng (ERD) và chỉ mục xem tại [`docs/ERD.md`](docs/ERD.md).

---

## 3. Chức năng chính theo từng vai trò

| Vai trò | Nhóm chức năng chính | Đường dẫn đại diện |
|---|---|---|
| **Khách hàng (`Customer`)** | - Xem trang chủ 3D, thực đơn, lọc danh mục, tìm kiếm, gợi ý món kết hợp & hộp chat tư vấn.<br>- Tùy chỉnh ly đồ uống 3D (Size, Nóng/Lạnh, mức đá `0%–100%`, Topping).<br>- Giỏ hàng Session, áp mã giảm giá, đặt hàng (`IdempotencyToken` chống gửi trùng).<br>- Đặt bàn theo khung giờ trên 3D / lưới 2D (tự chuyển khi tắt WebGL) / danh sách bàn phím.<br>- Quét QR gọi món tại bàn, thanh toán VietQR tự động khớp qua SePay, theo dõi đơn, hủy/đặt lại đơn. | `/`, `/menu`, `/product/{id}`, `/cart`, `/checkout`, `/reservation`, `/qr/{tableCode}`, `/orders`, `/account` |
| **Nhân viên (`Staff`)** | - Mở/đóng ca trực và đối soát doanh thu cuối ca.<br>- Quầy POS chạm nhanh: chọn bàn 3D, thêm món vào đơn mở của bàn, áp mã giảm giá, tính tiền thừa, in hóa đơn nhiệt/A5.<br>- Điều phối đơn hàng theo quy trình 3 bước (*Chờ xác nhận → Đang pha chế → Sẵn sàng / Hoàn thành*), tự trừ kho.<br>- Sơ đồ bàn 3D thời gian thực (Chuyển bàn, Gộp bàn, Đổi trạng thái), duyệt lịch đặt bàn & báo hết món nhanh. | `/staff/dashboard`, `/staff/pos`, `/staff/orders`, `/staff/tables`, `/staff/reservations`, `/staff/availability`, `/staff/customers` |
| **Quản trị viên (`Admin`)** | - Dashboard KPI, biểu đồ `Chart.js`, card dự báo doanh thu 7 ngày & huấn luyện lại mô hình ML.NET.<br>- Quản lý Danh mục, Sản phẩm (ảnh, Size, Topping, Công thức `Recipe`), Kho & Thẻ kho, Khuyến mãi.<br>- Kéo-thả bố cục bàn 3D lưu tọa độ `(PosX, PosY, Zone)` xuống DB.<br>- Quản lý Nhân sự, Khách hàng, Nhật ký thao tác (`AuditLog`), Cấu hình ngân hàng & SePay Webhook, Xuất Excel `.xlsx`. | `/admin/dashboard`, `/admin/products`, `/admin/inventory`, `/admin/tables`, `/admin/orders`, `/admin/promotions`, `/admin/employees`, `/admin/reports`, `/admin/settings`, `/admin/audit-logs` |

---

## 4. Bảng đối chiếu tiêu chí chấm điểm (Môn Lập trình Web Nâng cao)

| Tiêu chí giảng viên | Chức năng & Công nghệ đáp ứng | Minh chứng trong mã nguồn | Đánh giá & Nội dung còn thiếu |
|---|---|---|---|
| **1. Tên đề tài** | Hệ thống Quản lý Quán Cà phê Đạt Mộc Coffee (`3D WebGL + SePay Webhook + ML.NET`) | `README.md`, `Program.cs` | **Đạt đầy đủ.** |
| **2. Use Case tổng quát & phân rã** | Phân tách 3 nhóm người dùng (`Customer`, `Staff`, `Admin`) + tác nhân `SePay` | `README.md`, [`docs/PERMISSIONS.md`](docs/PERMISSIONS.md) | **Đạt.** Trình bày bằng sơ đồ & bảng trong Markdown (cần xuất file Word/StarUML nếu nộp bản cứng). |
| **3. Thiết kế CSDL (ERD)** | 22 bảng domain + Identity, khóa ngoại, chỉ mục duy nhất, `RowVersion`, Code-First Migrations | `Database/Entities/*`, `AppDbContext.cs`, [`docs/ERD.md`](docs/ERD.md) | **Đạt đầy đủ.** |
| **4a / 4b. Phát triển MVC (8,5 điểm)** | Phân tầng `Database – Backend – Frontend`, `Areas` (`Staff`, `Admin`), Razor Views, Validation tiếng Việt, DI Services | `Backend/Controllers/*`, `Backend/Services/*`, `Frontend/Views/*` | **Đạt đầy đủ.** Lưu ý chức năng Quên mật khẩu ở `Development` ghi link ra log, chưa gắn SMTP thật. |
| **4c. RESTful API & Frontend (10 điểm)** | RESTful API v1 (`/api/v1/*`), JWT Bearer, Swagger UI (`/swagger`), Frontend gọi API (`fetch`) cho lọc món, bàn 3D, chat, SePay | `Backend/Controllers/Api/*`, `Program.cs`, `Menu.cshtml`, `Reservation.cshtml` | **Đạt mức Hybrid MVC + API.** Chưa tách Frontend thành SPA độc lập (*React/Vue*); bản Render Free dùng SQLite nên reset khi khởi động lại container. |
| **Điểm cộng (+1đ): Mô hình Học máy** | 3 mô hình **ML.NET**: Dự báo doanh thu (`ForecastBySsa`), Gợi ý món (`MatrixFactorization`), Phân loại ý định chat (`SdcaMaximumEntropy`) | `MlPredictionService.cs`, `MlApiController.cs`, `MlPredictionServiceTests.cs` | **Đạt đầy đủ.** Mô hình huấn luyện trên dữ liệu seed và tự cải thiện khi có thêm đơn hàng thật. |
| **Bảo mật, Kiểm thử & Triển khai** | RBAC 3 vai trò, `PublicTable3DDto` ẩn dữ liệu khách, `ForwardedHeaders` HTTPS, chống trùng SePay & đặt bàn, **24/24** ca xUnit + Render live | `Permissions.cs`, `ForwardedHeadersConfigurator.cs`, `SePayPaymentService.cs`, `tests/CoffeeShop.Tests/*`, `Dockerfile` | **Đạt tốt.** Đã kiểm thử đơn vị, hồi quy và trình duyệt Desktop/Mobile cục bộ; chưa có Load Test (kiểm thử tải). |

---

## 5. Hình ảnh minh họa nổi bật

| Trang chủ 3D (Desktop) | Thực đơn & Thao tác `"Thêm vào giỏ"` |
| :---: | :---: |
| ![Trang chủ Desktop](docs/screenshots/home-desktop.png) | ![Thực đơn Desktop](docs/screenshots/menu-desktop.png) |
| **Đặt bàn 3D theo khung giờ** | **Chế độ Sơ đồ 2D dự phòng (khi tắt WebGL)** |
| ![Đặt bàn 3D Desktop](docs/screenshots/reservation-3d-desktop.png) | ![Đặt bàn 2D Fallback](docs/screenshots/reservation-2d-fallback.png) |
| **Trợ lý tư vấn khách hàng (không lộ kỹ thuật ML)** | **Giao diện Di động (Mobile `390×844`)** |
| ![Chatbot Desktop](docs/screenshots/chatbot-desktop.png) | ![Trang chủ Mobile](docs/screenshots/home-mobile.png) |

---

## 6. Hướng dẫn cài đặt và chạy dự án

### Chạy trên máy cá nhân (Windows + .NET 10 SDK + SQL Server)

```powershell
# 1. Khôi phục thư viện và cập nhật Database (tự tạo bảng qua EF Core Migration)
dotnet restore CoffeeShop.slnx
dotnet ef database update

# 2. Chạy ứng dụng (tự seed 22 món, 14 bàn 3D và 4 tài khoản mẫu ở môi trường Development)
dotnet run --urls "http://localhost:5099" --environment Development

# 3. Chạy bộ kiểm thử tự động (24/24 Unit & Regression Tests)
dotnet test CoffeeShop.slnx
```

Truy cập `http://localhost:5099` (hoặc `http://localhost:5099/swagger` cho RESTful API).

**Tài khoản mẫu (`Development`):** `admin@coffee.local` / `Admin@123` • `staff@coffee.local` / `Staff@123` • `customer@coffee.local` / `Customer@123`

### Chạy bằng Docker / Cấu hình SePay trên Render

```bash
docker build -t datmoc-coffee .
docker run -p 8080:8080 -e ASPNETCORE_ENVIRONMENT=Development -e SePay__ApiKey="<KHOA_BI_MAT>" datmoc-coffee
```

- **Render:** Thêm biến môi trường `SePay__ApiKey` (không lưu khóa thật vào Git).
- **SePay (`my.sepay.vn` → Webhooks):** Trỏ URL về `https://<ten-mien>/api/webhooks/sepay`, sự kiện **Có tiền vào**, xác thực **API Key** khớp `SePay__ApiKey`, định dạng `application/json` (nội dung QR tự động gắn tiền tố `SEVQR` chuẩn VietinBank).
