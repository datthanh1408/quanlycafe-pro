# Đạt Mộc Coffee – Hệ Thống Quản Lý Quán Cà Phê 3D

Website quản lý quán cà phê đa kênh (**Khách hàng – Nhân viên POS – Admin**) xây dựng trên **ASP.NET Core 10 MVC**, tích hợp **không gian & đồ uống 3D Three.js WebGL** (kèm chế độ 2D dự phòng), **thanh toán QR tự động SePay Webhook**, **đồng bộ thời gian thực SignalR** và **3 mô hình Học máy ML.NET**.

- **Live Demo (Render):** https://datmoccoffee.onrender.com
- **API Docs (Swagger UI):** https://datmoccoffee.onrender.com/swagger

---

## Mục lục

1. [Hình ảnh minh họa nổi bật](#1-hình-ảnh-minh-họa-nổi-bật)
2. [Giới thiệu & Công nghệ sử dụng](#2-giới-thiệu--công-nghệ-sử-dụng)
3. [Cấu trúc dự án & Luồng hoạt động](#3-cấu-trúc-dự-án--luồng-hoạt-động)
4. [Chức năng chính theo từng vai trò](#4-chức-năng-chính-theo-từng-vai-trò)
5. [Bảng đối chiếu tiêu chí chấm điểm (Môn Lập trình Web Nâng cao)](#5-bảng-đối-chiếu-tiêu-chí-chấm-điểm-môn-lập-trình-web-nâng-cao)
6. [Hướng dẫn cài đặt và chạy dự án](#6-hướng-dẫn-cài-đặt-và-chạy-dự-án)

---

## 1. Hình ảnh minh họa nổi bật

| Trang chủ Không gian 3D (Desktop) | Tùy chỉnh Ly đồ uống 3D (Three.js) |
| :---: | :---: |
| ![Trang chủ Desktop](docs/screenshots/home-desktop.png) | ![Tùy chỉnh Ly đồ uống 3D](docs/screenshots/drink-3d-customizer.png) |
| **Thanh toán QR tự động (SePay Webhook)** | **Chatbox AI Hỗ trợ khách hàng (ML.NET)** |
| ![Thanh toán QR SePay](docs/screenshots/sepay-qr-payment.png) | ![Chatbox AI Hỗ trợ](docs/screenshots/chatbot-desktop.png) |
| **Đặt bàn 3D theo khung giờ** | **Chế độ Sơ đồ 2D dự phòng (khi tắt WebGL)** |
| ![Đặt bàn 3D Desktop](docs/screenshots/reservation-3d-desktop.png) | ![Đặt bàn 2D Fallback](docs/screenshots/reservation-2d-fallback.png) |

**Giao diện Di động (`390×844`):**

![Trang chủ Mobile](docs/screenshots/home-mobile.png)

---

## 2. Giới thiệu & Công nghệ sử dụng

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

## 3. Cấu trúc dự án & Luồng hoạt động

### Sơ đồ cấu trúc dự án chi tiết

```text
quanlycafe-pro/
├── Program.cs                                     # Cấu hình DI, Identity, JWT, SignalR, Proxy HTTPS, Razor Engine & Seed khi khởi động
├── CoffeeShop.csproj                              # Khai báo .NET 10 Web SDK và toàn bộ gói NuGet (EF Core, ML.NET, ClosedXML, Swagger)
├── CoffeeShop.slnx                                # Solution gom dự án chính CoffeeShop và dự án kiểm thử CoffeeShop.Tests
├── Dockerfile                                     # Đóng gói Multi-stage (.NET 10 SDK build -> ASP.NET Core 10 runtime cổng 8080)
├── appsettings.json / appsettings.Development.json # Chuỗi kết nối SQL Server, cấu hình JWT, cờ Seed và SePay (không chứa key thật)
├── Properties/launchSettings.json                 # Cấu hình profile chạy thử trên máy cá nhân (port/env)
│
├── Database/                                      # === TẦNG DỮ LIỆU & ÁNH XẠ CSDL ===
│   ├── Context/
│   │   └── AppDbContext.cs                        # EF Core DbContext: khai báo 22 bảng nghiệp vụ, Fluent API, Unique Index & RowVersion
│   ├── Entities/
│   │   ├── IdentityEntities.cs                    # ApplicationUser (hồ sơ, điểm thưởng) & EmployeeProfile (chức vụ nhân viên)
│   │   ├── CatalogEntities.cs                     # Category, Product, ProductSize, Topping, ProductTopping (cấu hình 3D & menu)
│   │   ├── InventoryPromoEntities.cs              # Ingredient, Recipe (công thức trừ kho), StockTransaction, Promotion, PromotionUsage
│   │   ├── OrderEntities.cs                       # Order, OrderItem, OrderItemTopping, OrderStatusHistory, PaymentTransaction (SePay)
│   │   └── SystemEntities.cs                      # CafeTable (PosX/PosY/Zone), TableReservation, Shift, AuditLog, SystemSetting, PaymentMethodConfig
│   ├── Migrations/
│   │   ├── 20261102065850_InitialCreate.cs        # Migration khởi tạo toàn bộ lược đồ CSDL ban đầu
│   │   └── 20261204114850_AddSePayPaymentTransactions.cs # Migration bổ sung bảng PaymentTransactions & chỉ mục SePayTransactionId
│   └── Seeding/
│       ├── DbInitializer.cs                       # Nạp 3 vai trò, tài khoản mẫu, 5 danh mục, 22 món, 14 bàn 3D, nguyên liệu & đơn mẫu
│       └── SeedArtworkGenerator.cs                # Tạo ảnh SVG dự phòng mặc định (default-drink.svg) nếu thiếu
│
├── Backend/                                       # === TẦNG CONTROLLER, NGHIỆP VỤ & BẢO MẬT ===
│   ├── Controllers/
│   │   ├── Customer/
│   │   │   ├── HomeController.cs                  # Trang chủ (/), Giới thiệu (/about), Liên hệ (/contact) & Đặt bàn (/reservation)
│   │   │   ├── CatalogController.cs               # Thực đơn (/menu), Chi tiết món 3D (/product/{id}) & Quét QR tại bàn (/qr/{code})
│   │   │   ├── CartCheckoutController.cs          # Giỏ hàng (/cart), Thanh toán (/checkout) & Kết quả QR SePay (/checkout/success/{code})
│   │   │   ├── CustomerPortalController.cs        # Danh sách đơn (/orders), Chi tiết đơn (/orders/{code}), Hủy/Đặt lại & Hồ sơ (/account)
│   │   │   ├── AuthController.cs                  # Đăng nhập (/login), Đăng ký (/register), Đổi & Quên mật khẩu
│   │   │   └── ErrorController.cs                 # Trang báo lỗi tiếng Việt theo HTTP Code (/error/403, /error/404, /error/500)
│   │   ├── Staff/
│   │   │   ├── DashboardController.cs             # Tổng quan ca trực & Mở/Đóng ca đối soát tiền (/staff/dashboard)
│   │   │   ├── PosController.cs                   # Quầy bán hàng POS chạm nhanh & Áp mã giảm giá (/staff/pos)
│   │   │   ├── OrdersController.cs                # Xử lý đơn 3 bước, Xác nhận thanh toán & In hóa đơn K80/A5 (/staff/orders)
│   │   │   ├── TablesController.cs                # Điều phối bàn 3D (Chuyển/Gộp/Đổi trạng thái) & Duyệt đặt bàn (/staff/tables)
│   │   │   └── CustomersController.cs             # Báo hết món (/staff/availability), Tra cứu khách (/staff/customers) & Hồ sơ NV
│   │   ├── Admin/
│   │   │   ├── DashboardController.cs             # Dashboard KPI, biểu đồ Chart.js & Dự báo doanh thu ML.NET (/admin/dashboard)
│   │   │   ├── CatalogAdminController.cs          # CRUD Danh mục, Sản phẩm (Size/Topping/Công thức Recipe) & Topping
│   │   │   ├── InventoryAdminController.cs        # Quản lý Nguyên liệu, Nhập/Xuất kho & Thẻ kho (/admin/inventory)
│   │   │   ├── TablesAdminController.cs           # Quản lý Bàn & Lưu tọa độ kéo-thả 3D PosX/PosY/Zone (/admin/tables)
│   │   │   ├── OrdersAdminController.cs           # Giám sát đơn, Lùi trạng thái/Hoàn tiền, Xem GD SePay & Xuất Excel đơn
│   │   │   ├── PromotionsAdminController.cs       # Tạo & quản lý Mã khuyến mãi (% / số tiền cố định, ngưỡng đơn, giới hạn lượt)
│   │   │   ├── UsersAdminController.cs            # Quản lý Nhân viên (tạo/khóa/reset mật khẩu) & Khách hàng tích điểm
│   │   │   └── ReportsSettingsController.cs       # Báo cáo Excel tổng hợp, Nhật ký AuditLog & Cài đặt quán / SePay (/admin/settings)
│   │   ├── Api/
│   │   │   ├── AuthApiController.cs               # POST /api/v1/auth/login & GET /api/v1/auth/me (cấp phát JWT)
│   │   │   ├── ProductsApiController.cs           # RESTful CRUD Sản phẩm & Danh mục (/api/v1/products)
│   │   │   ├── OrdersApiController.cs             # RESTful API Đơn hàng (/api/v1/orders)
│   │   │   ├── TablesApiController.cs             # RESTful API Bàn & Đặt bàn (/api/v1/tables)
│   │   │   ├── DashboardApiController.cs          # API thống kê tổng quan cho Admin (/api/v1/dashboard/summary)
│   │   │   ├── MlApiController.cs                 # API Dự báo doanh thu, Gợi ý món, Huấn luyện lại & Chat AI (/api/v1/ml/*)
│   │   │   └── SePayWebhookController.cs          # Cổng POST /api/webhooks/sepay tiếp nhận biến động số dư tự động từ SePay
│   │   └── Realtime/RealtimeApiController.cs      # API nội bộ giao diện: /api/realtime/ping, /api/tables/3d, /api/payment/vietqr & status
│   ├── Services/                                  # 13 Service nghiệp vụ (Order, Pricing, Promotion, Inventory, Table, Shift, Report, Setting, Cart, Audit, VietQr, SePayPayment, MlPrediction)
│   ├── Models/                                    # ViewModels cho từng khu vực, ApiDtos, MlDtos, DomainEnums & PublicTable3DDto (ẩn thông tin khách khác)
│   ├── Security/Permissions.cs                    # Định nghĩa vai trò Admin, Staff, Customer & các Policy phân quyền
│   ├── Realtime/OrderHub.cs                       # SignalR Hub (/hubs/order) tách nhóm StaffAndAdmin và Order_<Code>
│   └── Helpers/                                   # FormatHelper (tiền VND, giờ VN), ImageUploadHelper & ForwardedHeadersConfigurator (HTTPS Proxy)
│
├── Frontend/                                      # === TẦNG GIAO DIỆN & ĐỒ HỌA WEBGL ===
│   ├── Views/
│   │   ├── Home/, Catalog/, CartCheckout/, CustomerPortal/, Auth/, Error/ # Các trang Razor cho Khách hàng & xác thực
│   │   ├── Areas/Staff/ & Areas/Admin/            # Các màn hình nghiệp vụ Nhân viên & Quản trị viên
│   │   └── Shared/                                # Layout 3 khu vực (_CustomerLayout, _StaffLayout, _AdminLayout) & Partial Views
│   └── wwwroot/
│       ├── css/                                   # tokens.css (màu thương hiệu #6F4E37 / #C8782A) & site.css
│       ├── js/                                    # three-drink-customizer.js (ly 3D), three-floorplan.js (bàn 3D + fallback), pos-app.js, realtime-hub.js
│       ├── images/                                # products/ (22 ảnh món JPEG tối ưu), vietinbank-qr.jpg & seed/default-drink.svg
│       └── lib/                                   # Thư viện đóng gói offline: Three.js, OrbitControls, Bootstrap 5.3, Icons, Chart.js, SignalR
│
├── docs/                                          # Tài liệu thiết kế (ERD.md, PERMISSIONS.md, ASSUMPTIONS.md, TEST_REPORT.md) & screenshots/
└── tests/CoffeeShop.Tests/                        # 4 bộ kiểm thử xUnit (24 tests): CoreBusinessRules, MlPrediction, SePayPayment, SecurityAndUxRegression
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

> Sơ đồ thực thể quan hệ chi tiết 22 bảng (ERD) xem tại [`docs/ERD.md`](docs/ERD.md).

---

## 4. Chức năng chính theo từng vai trò

| Vai trò | Nhóm chức năng chính | Đường dẫn đại diện |
|---|---|---|
| **Khách hàng (`Customer`)** | - Xem trang chủ 3D, thực đơn, lọc danh mục, tìm kiếm, gợi ý món kết hợp & hộp chat tư vấn.<br>- Tùy chỉnh ly đồ uống 3D (Size, Nóng/Lạnh, mức đá `0%–100%`, Topping).<br>- Giỏ hàng Session, áp mã giảm giá, đặt hàng (`IdempotencyToken` chống gửi trùng).<br>- Đặt bàn theo khung giờ trên 3D / lưới 2D (tự chuyển khi tắt WebGL) / danh sách bàn phím.<br>- Quét QR gọi món tại bàn, thanh toán VietQR tự động khớp qua SePay, theo dõi đơn, hủy/đặt lại đơn. | `/`, `/menu`, `/product/{id}`, `/cart`, `/checkout`, `/reservation`, `/qr/{tableCode}`, `/orders`, `/account` |
| **Nhân viên (`Staff`)** | - Mở/đóng ca trực và đối soát doanh thu cuối ca.<br>- Quầy POS chạm nhanh: chọn bàn 3D, thêm món vào đơn mở của bàn, áp mã giảm giá, tính tiền thừa, in hóa đơn nhiệt/A5.<br>- Điều phối đơn hàng theo quy trình 3 bước (*Chờ xác nhận → Đang pha chế → Sẵn sàng / Hoàn thành*), tự trừ kho.<br>- Sơ đồ bàn 3D thời gian thực (Chuyển bàn, Gộp bàn, Đổi trạng thái), duyệt lịch đặt bàn & báo hết món nhanh. | `/staff/dashboard`, `/staff/pos`, `/staff/orders`, `/staff/tables`, `/staff/reservations`, `/staff/availability`, `/staff/customers` |
| **Quản trị viên (`Admin`)** | - Dashboard KPI, biểu đồ `Chart.js`, card dự báo doanh thu 7 ngày & huấn luyện lại mô hình ML.NET.<br>- Quản lý Danh mục, Sản phẩm (ảnh, Size, Topping, Công thức `Recipe`), Kho & Thẻ kho, Khuyến mãi.<br>- Kéo-thả bố cục bàn 3D lưu tọa độ `(PosX, PosY, Zone)` xuống DB.<br>- Quản lý Nhân sự, Khách hàng, Nhật ký thao tác (`AuditLog`), Cấu hình ngân hàng & SePay Webhook, Xuất Excel `.xlsx`. | `/admin/dashboard`, `/admin/products`, `/admin/inventory`, `/admin/tables`, `/admin/orders`, `/admin/promotions`, `/admin/employees`, `/admin/reports`, `/admin/settings`, `/admin/audit-logs` |

---

## 5. Bảng đối chiếu tiêu chí chấm điểm (Môn Lập trình Web Nâng cao)

Bảng dưới đây đối chiếu từng tiêu chí chấm điểm của giảng viên với **mã nguồn thực tế**, **giao diện chạy thật** và **các giới hạn còn tồn tại**:

| Tiêu chí giảng viên | Chức năng & Công nghệ áp dụng | Minh chứng mã nguồn & giao diện (trực tiếp) | Mức độ đáp ứng & Hạn chế thực tế |
|---|---|---|---|
| **1. Tên đề tài** | Xác định rõ phạm vi, tên đề tài và mục tiêu hệ thống: *Quản lý Quán Cà phê 3D Đạt Mộc Coffee (`ASP.NET Core 10 MVC + Three.js + SePay + ML.NET`)*. | - File [`README.md`](README.md)<br>- Swagger metadata tại [`Program.cs`](Program.cs) | **Đạt đầy đủ.** Tên đề tài nhất quán từ tài liệu đến giao diện web và API. |
| **2. Xác định chức năng hệ thống (Use Case tổng quát & phân rã)** | Phân tách rạch ròi 3 tác nhân con người (`Customer`, `Staff`, `Admin`) và tác nhân ngoài `SePay Webhook`; mỗi vai trò có bảng chức năng, ma trận phân quyền và đường dẫn riêng. | - Mục 4 [`README.md`](README.md)<br>- Ma trận phân quyền [`docs/PERMISSIONS.md`](docs/PERMISSIONS.md)<br>- Chính sách truy cập tại [`Backend/Security/Permissions.cs`](Backend/Security/Permissions.cs) | **Đạt.** Tài liệu đặt trong Markdown; nếu giảng viên yêu cầu nộp file báo cáo Word/StarUML riêng cần xuất sơ đồ ra ảnh đính kèm báo cáo. |
| **3. Thiết kế CSDL (ERD)** | Thiết kế **22 bảng nghiệp vụ** chuẩn hóa quan hệ 1-1 (`ApplicationUser – EmployeeProfile`), 1-N (`Category – Product`, `Order – OrderItem`, `Order – PaymentTransaction`), N-N (`ProductTopping`); khóa ngoại `Restrict/Cascade`, Unique Index (`Email`, `Code`, `Slug`, `SePayTransactionId`) và `RowVersion` chống xung đột đồng thời. | - Sơ đồ đầy đủ tại [`docs/ERD.md`](docs/ERD.md)<br>- Entities: [`Database/Entities/`](Database/Entities)<br>- Fluent API: [`Database/Context/AppDbContext.cs`](Database/Context/AppDbContext.cs)<br>- Migrations: [`InitialCreate`](Database/Migrations/20261102065850_InitialCreate.cs) & [`AddSePayPaymentTransactions`](Database/Migrations/20261204114850_AddSePayPaymentTransactions.cs) | **Đạt đầy đủ.** Hỗ trợ cả SQL Server (`Local`) và tự động chuyển SQLite khi chạy container Docker Linux. |
| **4a / 4b. Phát triển theo mô hình MVC (8,5 điểm)** | Phân tách 3 tầng độc lập (**Database – Backend – Frontend**); dùng `Areas` (`Staff`, `Admin`), Razor View Engine tùy biến (`Program.cs`), 13 Service nghiệp vụ tiêm phụ thuộc (`DI`), ASP.NET Core Identity + RBAC (`Admin`/`Staff`/`Customer`), Validation tiếng Việt, Anti-Forgery Token, SignalR thời gian thực (`OrderHub`) và xuất báo cáo Excel `.xlsx` (`ClosedXML`). | - Controllers: [`Customer/`](Backend/Controllers/Customer), [`Staff/`](Backend/Controllers/Staff), [`Admin/`](Backend/Controllers/Admin)<br>- Services lõi: [`OrderService.cs`](Backend/Services/OrderService.cs), [`InventoryService.cs`](Backend/Services/InventoryService.cs), [`PricingService.cs`](Backend/Services/PricingService.cs), [`TableService.cs`](Backend/Services/TableService.cs), [`ReportService.cs`](Backend/Services/ReportService.cs)<br>- Giao diện: [`Frontend/Views/`](Frontend/Views) | **Đạt đầy đủ.** *Hạn chế:* luồng *Quên mật khẩu* ở môi trường `Development` đang ghi liên kết đặt lại ra log console ([`AuthController.cs`](Backend/Controllers/Customer/AuthController.cs)), chưa tích hợp máy chủ gửi email SMTP thật. |
| **4c. RESTful API & Frontend (10 điểm)** | Cung cấp **6 nhóm RESTful API v1** chuẩn HTTP Verb (`GET`, `POST`, `PUT`, `PATCH`, `DELETE`) kèm JSON DTO, tài liệu **Swagger UI** (`/swagger`), xác thực **JWT Bearer** (`/api/v1/auth/login`), và cổng **SePay Webhook**. Frontend tiêu thụ API bằng `fetch` bất đồng bộ (lọc món `/menu`, bản đồ bàn `/reservation`, gợi ý món `/product/{id}`, chat AI, kiểm tra thanh toán SePay) kết hợp **Three.js 3D WebGL** & **2D Fallback**. | - API Controllers: [`AuthApiController.cs`](Backend/Controllers/Api/AuthApiController.cs), [`ProductsApiController.cs`](Backend/Controllers/Api/ProductsApiController.cs), [`OrdersApiController.cs`](Backend/Controllers/Api/OrdersApiController.cs), [`TablesApiController.cs`](Backend/Controllers/Api/TablesApiController.cs), [`DashboardApiController.cs`](Backend/Controllers/Api/DashboardApiController.cs), [`MlApiController.cs`](Backend/Controllers/Api/MlApiController.cs)<br>- API UI nội bộ: [`RealtimeApiController.cs`](Backend/Controllers/Realtime/RealtimeApiController.cs)<br>- Client JS: [`three-drink-customizer.js`](Frontend/wwwroot/js/three-drink-customizer.js), [`three-floorplan.js`](Frontend/wwwroot/js/three-floorplan.js), [`Menu.cshtml`](Frontend/Views/Catalog/Menu.cshtml) | **Đạt mức Hybrid MVC + RESTful API.** *Hạn chế:* Frontend là **Razor MVC kết hợp ES Module Vanilla JS** gọi RESTful API, **chưa tách thành một dự án SPA độc lập** (*React / Angular / Vue*). Trên Render gói Free dùng SQLite nên dữ liệu tạo thêm có thể bị reset khi container ngủ và khởi động lại. |
| **Điểm cộng (+1 điểm): Sử dụng các mô hình Học máy (`ML.NET`)** | Tích hợp thật **3 mô hình Học máy bằng `Microsoft.ML 4.0.2`**:<br>1. **Dự báo doanh thu 7 ngày (`ForecastBySsa`):** hiển thị biểu đồ & số liệu tại `/admin/dashboard`.<br>2. **Gợi ý món đi kèm (`MatrixFactorization`):** gợi ý "Khách thường gọi kèm" trên `/product/{id}` (ẩn điểm kỹ thuật với khách).<br>3. **Phân loại ý định Chatbot (`SdcaMaximumEntropy`):** trả lời hỏi món, bàn trống, khuyến mãi, giờ mở cửa; hỗ trợ nút **Huấn luyện lại (`POST /api/v1/ml/retrain`)**. | - Cài đặt mô hình: [`MlPredictionService.cs`](Backend/Services/MlPredictionService.cs)<br>- Endpoints: [`MlApiController.cs`](Backend/Controllers/Api/MlApiController.cs)<br>- Giao diện: [`Admin/Dashboard/Index.cshtml`](Frontend/Views/Areas/Admin/Dashboard/Index.cshtml), [`Detail.cshtml`](Frontend/Views/Catalog/Detail.cshtml), [`_CustomerLayout.cshtml`](Frontend/Views/Shared/_CustomerLayout.cshtml)<br>- Kiểm thử: **5/5 ca PASS** tại [`MlPredictionServiceTests.cs`](tests/CoffeeShop.Tests/MlPredictionServiceTests.cs) | **Đạt đầy đủ.** *Lưu ý:* Khi mới khởi tạo DB chưa có nhiều đơn thật, mô hình dùng tập dữ liệu seed ban đầu và tự nâng độ chính xác khi có thêm lịch sử bán hàng. |
| **Bảo mật, Thanh toán SePay, Kiểm thử & Triển khai** | - **Bảo mật dữ liệu (P1):** DTO riêng `PublicTable3DDto` chặn lộ tên khách đặt bàn & `ActiveOrderId`; SignalR tách kênh công khai & `StaffAndAdmin`; `ForwardedHeadersConfigurator` giữ `HTTPS` khi chuyển hướng sau Proxy Render.<br>- **Thanh toán thật:** `SePayPaymentService` xác thực `Authorization: Apikey`, chuẩn hóa mã `SEVQR CF...`, chống xử lý trùng `SePayTransactionId`, kiểm tra thiếu/đủ tiền.<br>- **Kiểm thử tự động:** **24/24 xUnit tests đạt**, đã kiểm thử trình duyệt thật cả Desktop (`1440×900`), Mobile (`390×844`), bàn phím & tắt WebGL. | - SePay: [`SePayWebhookController.cs`](Backend/Controllers/Api/SePayWebhookController.cs), [`SePayPaymentService.cs`](Backend/Services/SePayPaymentService.cs)<br>- Proxy & Bảo mật: [`ForwardedHeadersConfigurator.cs`](Backend/Helpers/ForwardedHeadersConfigurator.cs)<br>- Bộ Test (`24/24 PASS`): [`CoreBusinessRulesTests.cs`](tests/CoffeeShop.Tests/CoreBusinessRulesTests.cs) (`8`), [`MlPredictionServiceTests.cs`](tests/CoffeeShop.Tests/MlPredictionServiceTests.cs) (`5`), [`SePayPaymentServiceTests.cs`](tests/CoffeeShop.Tests/SePayPaymentServiceTests.cs) (`6`), [`SecurityAndUxRegressionTests.cs`](tests/CoffeeShop.Tests/SecurityAndUxRegressionTests.cs) (`5`)<br>- Container: [`Dockerfile`](Dockerfile) | **Đạt tốt.** Đã kiểm thử đơn vị, hồi quy và luồng trình duyệt cục bộ; chưa thực hiện kiểm thử chịu tải lớn (Load Test). |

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
