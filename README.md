# Đạt Mộc Coffee – Hệ Thống Quản Lý Quán Cà Phê 3D & Bán Hàng Đa Kênh

> Giải pháp quản lý vận hành quán cà phê toàn diện (**Khách hàng trực tuyến – Quầy POS Nhân viên – Quản trị Back-office**) kết hợp **mô phỏng không gian & đồ uống 3D bằng Three.js WebGL**, **đối soát thanh toán tự động qua SePay Webhook**, **đồng bộ thời gian thực SignalR**, **RESTful API v1 (JWT + Swagger)** và **3 mô hình Học máy ML.NET**.

- **Bản chạy thử trực tuyến (Live Demo trên Render):** https://datmoccoffee.onrender.com
- **Tài liệu RESTful API tương tác (Swagger UI):** https://datmoccoffee.onrender.com/swagger
- **Kho mã nguồn (GitHub Repository):** https://github.com/datthanh1408/quanlycafe-pro

---

## Mục Lục

1. [Giới thiệu website](#1-giới-thiệu-website)
2. [Công nghệ sử dụng](#2-công-nghệ-sử-dụng)
3. [Chức năng chính](#3-chức-năng-chính)
4. [Cấu trúc dự án](#4-cấu-trúc-dự-án)
5. [Kiến trúc hệ thống](#5-kiến-trúc-hệ-thống)
6. [Cơ sở dữ liệu (ERD)](#6-cơ-sở-dữ-liệu-erd)
7. [Luồng nghiệp vụ](#7-luồng-nghiệp-vụ)
8. [Tiêu chí đánh giá (Đối chiếu đề tài môn Lập trình Web Nâng cao)](#8-tiêu-chí-đánh-giá-đối-chiếu-đề-tài-môn-lập-trình-web-nâng-cao)
9. [Hình ảnh minh họa](#9-hình-ảnh-minh-họa)
10. [Hướng dẫn cài đặt, kiểm thử & triển khai](#10-hướng-dẫn-cài-đặt-kiểm-thử--triển-khai)

---

## 1. Giới thiệu website

**Đạt Mộc Coffee** được xây dựng nhằm giải quyết bài toán số hóa quy trình từ lúc khách xem thực đơn, tùy chỉnh đồ uống, đặt bàn trước đến lúc nhân viên pha chế, thu ngân chốt ca và chủ quán theo dõi doanh thu – tồn kho theo công thức định lượng.

**Điểm nổi bật của dự án:**
- **Trải nghiệm 3D WebGL (đồ họa web 3D) gắn dữ liệu thật:** Xem không gian quán 3 khu vực (*Tầng 1, Tầng 2, Sân vườn*), chọn bàn trống theo khung giờ, tùy chỉnh ly đồ uống/bánh 3D (Size S/M/L, Nóng/Đá, mức đá `0%–100%`, Topping) và kéo-thả chỉnh sửa sơ đồ bàn 3D ở trang Quản trị. Có **chế độ 2D dự phòng (Fallback)** tự động bật khi thiết bị tắt WebGL.
- **Thanh toán chuyển khoản QR tự động qua SePay Webhook (thông báo giao dịch tự động):** Sinh mã QR riêng cho từng đơn kèm nội dung chuẩn `SEVQR <MãĐơn>`, tự động xác thực `API Key`, chống trùng lặp giao dịch (`Idempotency`), đối chiếu đúng số tiền và đồng bộ trạng thái **Đã thanh toán** ngay lập tức lên cả 3 màn hình Khách hàng – Nhân viên – Admin.
- **Quản lý kho theo công thức định lượng (`Recipe`):** Tự động trừ nguyên liệu khi đơn chuyển sang **Đang pha chế**, chặn âm kho và ghi thẻ kho chi tiết.
- **Tích hợp 3 mô hình Học máy (`ML.NET`):** Dự báo doanh thu 7 ngày (`SSA Time-Series`), gợi ý món đi kèm (`Matrix Factorization`) và trợ lý chat phân loại ý định (`SdcaMaximumEntropy`).
- **Bảo vệ dữ liệu & an toàn triển khai sau Proxy (máy chủ trung gian):** Tách DTO công khai cho sơ đồ bàn (`PublicTable3DDto`) để không rò rỉ tên khách đặt bàn hay mã đơn nội bộ; cấu hình `ForwardedHeaders` bảo toàn chuyển hướng `HTTPS` khi chạy sau proxy của Render.

---

## 2. Công nghệ sử dụng

| Nhóm công nghệ | Công nghệ / Thư viện | Phiên bản / Ghi chú thực tế trong mã nguồn |
|---|---|---|
| **Ngôn ngữ & Framework (khung phát triển)** | C# / ASP.NET Core MVC | `.NET 10.0` (`net10.0`) theo mô hình 3 lớp `Database – Backend – Frontend` |
| **ORM & Cơ sở dữ liệu** | Entity Framework Core (ánh xạ quan hệ – đối tượng), SQL Server & SQLite | `Microsoft.EntityFrameworkCore.SqlServer 10.0.*` (Local), `Sqlite 10.0.14` (tự chuyển đổi khi chạy Linux/Container) |
| **Xác thực & Phân quyền** | ASP.NET Core Identity & JWT Bearer (mã xác thực API) | Cookie Auth (Web MVC) + JWT (`JwtBearer 10.0.*`) cho RESTful API v1, 3 vai trò (`Admin`, `Staff`, `Customer`) |
| **Thời gian thực (Real-time)** | ASP.NET Core SignalR | Hub `/hubs/order` + tự động Fallback Polling (kiểm tra định kỳ) khi rớt mạng |
| **Học máy (Machine Learning)** | `ML.NET` (`Microsoft.ML`, `Recommender`, `TimeSeries`) | `4.0.2` / `0.22.2` cho Dự báo doanh thu, Gợi ý món & Chatbot |
| **Đồ họa 3D & Giao diện** | Three.js WebGL, Bootstrap, Bootstrap Icons, Chart.js | Đóng gói 100% cục bộ tại `Frontend/wwwroot/lib/` (`Three.js` + `OrbitControls`, `Bootstrap 5.3`, `Chart.js`) |
| **Thanh toán & Đối soát** | SePay Webhook + VietQR Napas 247 | Sinh QR động (`qr.sepay.vn` + dự phòng `img.vietqr.io`), nhận biến động số dư VietinBank |
| **Tài liệu API & Xuất báo cáo** | Swashbuckle Swagger UI, ClosedXML | `Swashbuckle.AspNetCore 7.2.0` (`/swagger`), `ClosedXML 0.105.1` (xuất file `.xlsx`) |
| **Kiểm thử tự động (Testing)** | `xUnit` + EF Core SQLite In-Memory (CSDL trong bộ nhớ) | `xunit 2.9.2` với 24 ca kiểm thử đơn vị (Unit Test) và kiểm thử hồi quy (Regression Test) |
| **Đóng gói & Triển khai (Deployment)** | Docker (Multi-stage build) & Render | `Dockerfile` chạy trên cổng `8080`, tự chạy Migration & Seeding khi khởi động |

---

## 3. Chức năng chính

### Sơ đồ Use Case (ca sử dụng) tổng quát

```mermaid
flowchart LR
    Guest["Khách vãng lai / Khách hàng (Customer)"]
    Staff["Nhân viên quầy (Staff)"]
    Admin["Quản trị viên (Admin)"]
    SePay["Hệ thống SePay (Webhook)"]

    Guest --> UC1["Xem trang chủ 3D & Thực đơn (/menu)"]
    Guest --> UC2["Tùy chỉnh ly đồ uống 3D (/product/id)"]
    Guest --> UC3["Giỏ hàng & Đặt món Online (/cart, /checkout)"]
    Guest --> UC4["Đặt bàn theo khung giờ 3D hoặc 2D (/reservation)"]
    Guest --> UC5["Quét QR tại bàn & Theo dõi đơn (/qr, /orders)"]
    Guest --> UC6["Chat tư vấn món & Quản lý hồ sơ (/account)"]

    Staff --> UC7["Mở/Đóng ca & Đối soát tiền (/staff/dashboard)"]
    Staff --> UC8["Bán hàng tại quầy POS (/staff/pos)"]
    Staff --> UC9["Xử lý đơn 3 bước & In hóa đơn (/staff/orders)"]
    Staff --> UC10["Điều phối bàn 3D: Chuyển/Gộp bàn (/staff/tables)"]
    Staff --> UC11["Duyệt lịch đặt bàn & Báo hết món (/staff/reservations)"]

    Admin --> UC12["Dashboard KPI, Chart.js & Dự báo ML.NET (/admin)"]
    Admin --> UC13["Quản lý Thực đơn, Size, Topping & Công thức (/admin/products)"]
    Admin --> UC14["Quản lý Kho, Nhập/Xuất & Hao hụt (/admin/inventory)"]
    Admin --> UC15["Kéo-thả bố cục Bàn 3D & Khuyến mãi (/admin/tables)"]
    Admin --> UC16["Quản lý Nhân sự, Khách hàng & Audit Log (/admin/employees)"]
    Admin --> UC17["Cấu hình SePay, Cửa hàng & Xuất Excel (/admin/reports, /admin/settings)"]

    SePay --> UC18["Gửi Webhook biến động số dư (/api/webhooks/sepay)"]
```

### Phân rã chức năng theo từng vai trò

1. **Khách hàng (`Customer` – `_CustomerLayout`):**
   - Khám phá thực đơn (`/menu`), lọc danh mục, tìm kiếm theo từ khóa, xem gợi ý món kết hợp từ API Học máy.
   - Tùy chỉnh món 3D thời gian thực (`/product/{id}`): chọn Size (`S/M/L`), nhiệt độ (Nóng/Đá), độ ngọt, lượng đá (`0%–100%`) và nhiều Topping.
   - Giỏ hàng lưu Session trước/sau đăng nhập (`/cart`), áp mã khuyến mãi có kiểm tra ngưỡng tối thiểu, hạn sử dụng và trần giảm.
   - Đặt bàn theo ngày giờ thực tế (`/reservation`): hỗ trợ cả sơ đồ 3D, lưới 2D (tự chuyển khi không có WebGL) và danh sách bàn điều hướng bằng bàn phím; tự kiểm tra giờ mở cửa, sức chứa và khóa chống đặt trùng giờ.
   - Đặt món mang đi/tại bàn/giao hàng (`/checkout`), thanh toán VietQR tự động cập nhật sau khi chuyển khoản (`/checkout/success/{code}`), xem lịch sử đơn, hủy đơn còn `Chờ xác nhận` hoặc đặt lại đơn cũ (`/orders`, `/account`).
2. **Nhân viên (`Staff` – `_StaffLayout`):**
   - Dashboard ca trực (`/staff/dashboard`): mở ca/đóng ca với tiền đầu ca – tiền thực thu, nhận thông báo đơn mới & lịch đặt bàn qua SignalR.
   - Quầy POS cảm ứng (`/staff/pos`): lên đơn nhanh, chọn bàn qua modal 3D, thêm món vào đơn mở của bàn, áp mã giảm giá, tính tiền thừa, xuất phiếu in nhiệt/A5 (`/staff/orders/receipt/{id}`).
   - Điều phối đơn & Bàn (`/staff/orders`, `/staff/tables`, `/staff/reservations`): duyệt/pha chế/hoàn thành đơn, chuyển bàn, gộp bàn, báo hết món nhanh (`/staff/availability`), tra cứu tích điểm khách (`/staff/customers`).
3. **Quản trị viên (`Admin` – `_AdminLayout`):**
   - Tổng quan KPI, biểu đồ doanh thu `Chart.js` và card **Dự báo doanh thu 7 ngày + Retrain ML.NET** (`/admin/dashboard`).
   - Quản trị Danh mục, Sản phẩm (kèm ảnh thật, màu chất lỏng 3D, Size, Topping, Công thức nguyên liệu `Recipe`), Kho nguyên liệu & thẻ kho, Mã khuyến mãi, Nhân sự, Khách hàng, Nhật ký thao tác hệ thống (`AuditLog`), Cấu hình ngân hàng & SePay Webhook (`/admin/settings`), Xuất Excel `.xlsx` (`/admin/orders/export-excel`, `/admin/reports/export-excel`).

---

## 4. Cấu trúc dự án

Mã nguồn được tổ chức gọn thành **3 trụ cột chính (`Database` – `Backend` – `Frontend`)**, đi kèm thư mục tài liệu (`docs`) và kiểm thử (`tests`):

```text
quanlycafe-pro/
├── Program.cs                           # Khởi tạo DI (tiêm phụ thuộc), Identity, JWT, SignalR, Proxy & Seeding
├── Dockerfile                           # Cấu hình Build & Runtime container (.NET 10, cổng 8080)
├── CoffeeShop.csproj / CoffeeShop.slnx  # File dự án và solution
├── appsettings*.json                    # Cấu hình kết nối DB, JWT, SePay (không chứa secret thật)
│
├── Database/                            # === TẦNG DỮ LIỆU ===
│   ├── Context/AppDbContext.cs          # DbContext ánh xạ 22 bảng domain + Identity, Index & RowVersion
│   ├── Entities/                        # Thực thể: Identity, Catalog, Order (+ PaymentTransaction), InventoryPromo, System
│   ├── Migrations/                      # Code-First Migrations (InitialCreate, AddSePayPaymentTransactions)
│   └── Seeding/                         # DbInitializer (dữ liệu mẫu) & SeedArtworkGenerator (ảnh SVG fallback)
│
├── Backend/                             # === TẦNG XỬ LÝ & NGHIỆP VỤ ===
│   ├── Controllers/
│   │   ├── Customer/                    # Home, Catalog, CartCheckout, CustomerPortal, Auth, Error
│   │   ├── Staff/                       # Dashboard, Pos, Orders, Tables, Customers
│   │   ├── Admin/                       # Dashboard, CatalogAdmin, InventoryAdmin, OrdersAdmin, PromotionsAdmin, TablesAdmin, UsersAdmin, ReportsSettings
│   │   ├── Api/                         # RESTful API v1 (Auth, Products, Orders, Tables, Dashboard, Ml) & SePayWebhookController
│   │   └── Realtime/RealtimeApiController.cs # Ping, trạng thái thanh toán, VietQR, bản đồ bàn 3D công khai/nội bộ
│   ├── Services/                        # 13 Service nghiệp vụ (Order, Pricing, Promotion, Table, Inventory, Shift, Report, Setting, VietQr, SePayPayment, MlPrediction, Cart, Audit)
│   ├── Models/                          # ViewModels, DomainEnums, ApiDtos, MlDtos, CommonViewModels (kèm PublicTable3DDto)
│   ├── Security/Permissions.cs          # Định nghĩa Vai trò (Roles) và Chính sách phân quyền (Policies)
│   ├── Realtime/OrderHub.cs             # SignalR Hub (/hubs/order) với nhóm StaffAndAdmin và Order_<Code>
│   └── Helpers/                         # FormatHelper, ImageUploadHelper, ForwardedHeadersConfigurator
│
├── Frontend/                            # === TẦNG GIAO DIỆN & TÀI NGUYÊN TĨNH ===
│   ├── Views/                           # Razor Views cho Customer, Auth, Error và Areas/Staff, Areas/Admin
│   └── wwwroot/
│       ├── css/                         # tokens.css (biến màu thương hiệu) & site.css
│       ├── js/                          # three-drink-customizer.js, three-floorplan.js, pos-app.js, realtime-hub.js
│       ├── images/                      # products/ (22 ảnh món JPEG thật), vietinbank-qr.jpg, seed/default-drink.svg
│       └── lib/                         # Thư viện offline: Three.js, OrbitControls, Bootstrap 5.3, Chart.js, SignalR
│
├── docs/                                # Tài liệu kỹ thuật (ERD, PERMISSIONS, ASSUMPTIONS, TEST_REPORT, screenshots/)
└── tests/CoffeeShop.Tests/              # 4 bộ test xUnit (CoreBusinessRules, MlPrediction, SePayPayment, SecurityAndUxRegression)
```

---

## 5. Kiến trúc hệ thống

### Sơ đồ liên kết các thành phần (Architecture Diagram)

```mermaid
flowchart TD
    Client["Trình duyệt Khách / Thu ngân POS / Admin (Razor Views + Vanilla JS + Three.js WebGL + SignalR Client)"]
    ExternalApi["Ứng dụng ngoài / Swagger UI (JSON + JWT Bearer)"]
    SePayCloud["Máy chủ SePay (my.sepay.vn)"]

    Proxy["Reverse Proxy HTTPS - Render (X-Forwarded-Proto / ForwardedHeadersConfigurator)"]

    subgraph App["ASP.NET Core 10 Web Application"]
        MVC["MVC Controllers (Customer / Staff / Admin Areas)"]
        RestApi["RESTful API v1 (/api/v1/* + /swagger)"]
        Webhook["SePayWebhookController (/api/webhooks/sepay)"]
        Hub["SignalR OrderHub (/hubs/order)"]
        Services["Tầng Services (13 Business Services + IMlPredictionService ML.NET)"]
        EF["EF Core AppDbContext (Code-First + RowVersion)"]
    end

    DB[("SQL Server (Local) / SQLite (Docker Linux)")]
    VietQR["Dịch vụ ảnh QR (qr.sepay.vn + dự phòng img.vietqr.io)"]

    Client -->|"HTTPS / WebSocket"| Proxy
    ExternalApi -->|"HTTPS + JWT"| Proxy
    SePayCloud -->|"POST JSON + Apikey Header"| Proxy
    Client -.->|"Tải ảnh QR thanh toán"| VietQR

    Proxy --> MVC
    Proxy --> RestApi
    Proxy --> Webhook
    Proxy --> Hub

    MVC --> Services
    RestApi --> Services
    Webhook --> Services
    Services --> Hub
    Services --> EF
    EF --> DB
```

### Danh sách nhóm RESTful API v1 & Webhook (tài liệu hóa tại `/swagger`)

| Nhóm API | Route gốc | Các Endpoint chính | Cơ chế bảo vệ |
|---|---|---|---|
| **Xác thực (Auth API)** | `/api/v1/auth` | `POST /login`, `GET /me` | JWT Bearer (mở riêng `login`) |
| **Sản phẩm (Products API)** | `/api/v1/products` | `GET /`, `GET /categories`, `GET /{id}`, `POST /`, `PUT /{id}`, `PATCH /{id}/availability`, `DELETE /{id}` | `GET` công khai; ghi dữ liệu yêu cầu `Admin` / `Staff` |
| **Đơn hàng (Orders API)** | `/api/v1/orders` | `GET /`, `GET /{id}`, `POST /`, `PATCH /{id}/status`, `POST /{id}/confirm-payment`, `POST /{id}/cancel` | JWT / Identity theo vai trò và chủ sở hữu |
| **Bàn & Đặt bàn (Tables API)** | `/api/v1/tables` | `GET /` (trả `PublicTable3DDto` cho khách), `POST /reservations`, `PATCH /{id}/status` | `GET`/`POST` công khai có lọc dữ liệu; đổi trạng thái cần `Staff` |
| **Dashboard API** | `/api/v1/dashboard` | `GET /summary` | Yêu cầu vai trò `Admin` |
| **Học máy (ML.NET API)** | `/api/v1/ml` | `GET /forecast-revenue` (`Admin`), `GET /recommend`, `POST /retrain` (`Admin`), `POST /chat` | Phân quyền theo endpoint |
| **Webhook & Realtime** | `/api/webhooks/sepay`, `/api/*` | `POST /api/webhooks/sepay`, `GET /api/tables/3d`, `GET /api/payment/vietqr`, `GET /api/payment/status/{orderCode}` | SePay kiểm tra `Authorization: Apikey` theo constant-time (hằng thời gian) |

---

## 6. Cơ sở dữ liệu (ERD)

Hệ thống quản lý dữ liệu bằng **Entity Framework Core Code-First** với tổng cộng **22 bảng nghiệp vụ** (chưa tính bảng hệ thống của ASP.NET Core Identity). Khóa chống xung đột cập nhật đồng thời (`RowVersion`) được áp dụng trên `CafeTable`, `Order` và `Ingredient`.

```mermaid
erDiagram
    ApplicationUser ||--o| EmployeeProfile : "ho so nhan vien"
    ApplicationUser ||--o{ Order : "khach dat don"
    ApplicationUser ||--o{ Order : "nhan vien xu ly"
    ApplicationUser ||--o{ PromotionUsage : "luot dung ma"
    ApplicationUser ||--o{ Shift : "mo va dong ca"
    ApplicationUser ||--o{ AuditLog : "nhat ky thao tac"

    Category ||--o{ Product : "phan loai"
    Product ||--o{ ProductSize : "gia theo size"
    Product ||--o{ ProductTopping : "cho phep topping"
    Topping ||--o{ ProductTopping : "gan vao mon"
    Product ||--o{ Recipe : "dinh luong pha che"
    Ingredient ||--o{ Recipe : "nguyen lieu"
    Ingredient ||--o{ StockTransaction : "the kho"

    CafeTable ||--o{ TableReservation : "lich dat ban"
    CafeTable ||--o{ Order : "don tai ban"
    Shift ||--o{ Order : "doanh thu ca"
    Promotion ||--o{ Order : "ap dung giam gia"
    Promotion ||--o{ PromotionUsage : "theo doi gioi han"

    Order ||--o{ OrderItem : "chi tiet mon"
    OrderItem ||--o{ OrderItemTopping : "topping da chon"
    Order ||--o{ OrderStatusHistory : "lich su trang thai"
    Order ||--o{ StockTransaction : "tru kho tu dong"
    Order ||--o{ PaymentTransaction : "giao dich SePay"
```

| Cụm bảng | Danh sách bảng thực tế (`DbSet`) | Ràng buộc & Chỉ mục (Index) nổi bật |
|---|---|---|
| **Tài khoản & Ca trực** | `ApplicationUser`, `EmployeeProfile`, `Shift`, `AuditLog` | `Email` duy nhất; `EmployeeProfile.UserId` duy nhất (`1 - 0..1`) |
| **Thực đơn & Công thức** | `Category`, `Product`, `ProductSize`, `Topping`, `ProductTopping`, `Ingredient`, `Recipe`, `StockTransaction` | `Category.Slug` duy nhất; `ProductTopping` khóa chính kép; `Ingredient.Code` duy nhất + `RowVersion` |
| **Bàn & Đặt chỗ** | `Tables` (`CafeTable`), `TableReservation` | `CafeTable.Code` duy nhất + `RowVersion`; lưu tọa độ `(PosX, PosY, Zone)` cho không gian 3D |
| **Đơn hàng, Khuyến mãi & Thanh toán** | `Order`, `OrderItem`, `OrderItemTopping`, `OrderStatusHistory`, `Promotion`, `PromotionUsage`, `PaymentTransaction` | `Order.Code` duy nhất + `RowVersion`; `PaymentTransaction.SePayTransactionId` chỉ mục duy nhất chống xác nhận trùng Webhook |
| **Cấu hình động** | `SystemSetting`, `PaymentMethodConfig` | Lưu tên quán, màu thương hiệu, giờ mở cửa, phí ship, ngưỡng tích điểm, ngân hàng & SePay key |

> Xem chi tiết từng cột và kiểu dữ liệu tại [`docs/ERD.md`](docs/ERD.md).

---

## 7. Luồng nghiệp vụ

### 7.1. Quy trình đặt món, pha chế 3 bước & tự động trừ kho

```mermaid
flowchart LR
    A["Khách / Thu ngân POS tạo đơn"] --> B["PricingService tính Size + Topping + Ship + Promo"]
    B --> C["Đơn mới: Chờ xác nhận (Pending)"]
    C -->|"Nhân viên xác nhận hoặc POS / QR xác nhận"| D["Đang pha chế (Brewing)"]
    D -->|"Database Transaction"| E["InventoryService trừ kho theo Recipe (chặn âm kho)"]
    E --> F["Sẵn sàng / Đang giao"]
    F -->|"Kiểm tra PaymentStatus == Paid"| G["Hoàn thành (Completed) & Giải phóng bàn"]
```

### 7.2. Quy trình đặt bàn 3D/2D theo khung giờ & bảo vệ dữ liệu

```mermaid
flowchart TD
    T1["Khách chọn Ngày giờ + Khu vực (/reservation)"] --> T2["Gọi /api/tables/3d trả PublicTable3DDto (ẩn tên khách khác & ID đơn)"]
    T2 --> T3["Chọn bàn trên Canvas 3D, Lưới 2D (Fallback không WebGL) hoặc Select bàn phím"]
    T3 --> T4["Gửi POST /reservation kèm IdempotencyToken"]
    T4 --> T5{"Kiểm tra giờ mở cửa, sức chứa & SemaphoreSlim chống trùng?"}
    T5 -->|"Vi phạm / Trùng khung giờ"| T6["Trả thông báo tiếng Việt, giữ nguyên form"]
    T5 -->|"Hợp lệ"| T7["Lưu TableReservation + phát SignalR riêng: Khách nhận mã bàn, Staff nhận chi tiết"]
```

### 7.3. Quy trình thanh toán chuyển khoản QR tự động qua SePay

```mermaid
sequenceDiagram
    actor K as Khách hàng
    participant W as Website (Success / OrderDetail)
    participant S as Server Đạt Mộc Coffee
    participant B as Ngân hàng & SePay

    K->>W: Chọn thanh toán Chuyển khoản QR
    W->>S: Sinh mã QR (qr.sepay.vn, dự phòng img.vietqr.io) kèm nội dung "SEVQR CFyyMMddNNNN"
    W-->>K: Hiển thị QR khung cố định + lắng nghe SignalR & kiểm tra mỗi 4s
    K->>B: Quét QR & chuyển khoản tiền thật vào VietinBank
    B->>S: SePay gọi POST /api/webhooks/sepay (Header Authorization: Apikey)
    S->>S: Kiểm tra API Key, lọc SePayTransactionId (chống trùng), tách mã CF & đối chiếu số tiền
    alt Tiền nhận >= Tổng đơn hàng
        S->>S: Cập nhật PaymentStatus = Paid & lưu PaymentTransaction trong Transaction
        S-->>W: Đẩy SignalR "OrderPaid" tới Khách, POS Nhân viên và Admin
        W-->>K: Màn hình tự chuyển sang "Thanh toán thành công!"
    else Chuyển thiếu tiền
        S->>S: Lưu MatchStatus = Underpaid, giữ Unpaid & cảnh báo quầy
    end
```

---

## 8. Tiêu chí đánh giá (Đối chiếu đề tài môn Lập trình Web Nâng cao)

Bảng dưới đây đối chiếu trung thực hiện trạng mã nguồn với **khung đánh giá bài tập lớn môn Lập trình Web Nâng cao**:

| Tiêu chí giảng viên | Chức năng & Công nghệ đáp ứng trong dự án | Mã nguồn & Giao diện minh chứng | Mức độ đáp ứng | Nội dung còn thiếu / Hạn chế cần lưu ý |
|---|---|---|---|---|
| **1. Tên đề tài** | Đề tài rõ ràng: *Hệ thống Quản lý Quán Cà phê Đạt Mộc Coffee (3D WebGL + SePay + ML.NET)* | `README.md`, `Program.cs` | **Đáp ứng đầy đủ** | Không |
| **2. Xác định chức năng hệ thống (Use Case tổng quát & phân rã)** | Đầy đủ Use Case theo 3 nhóm người dùng (`Customer`, `Staff`, `Admin`) và tác nhân SePay | Sơ đồ Use Case & phân rã ở Mục 3 `README.md`, [`docs/PERMISSIONS.md`](docs/PERMISSIONS.md) | **Đáp ứng đầy đủ** | Sơ đồ đang trình bày bằng Mermaid trong Markdown; nếu giảng viên yêu cầu file báo cáo Word/StarUML riêng cần xuất ảnh từ Mermaid này |
| **3. Thiết kế CSDL ERD** | Mô hình quan hệ 22 bảng domain + Identity, khóa ngoại, chỉ mục duy nhất, `RowVersion`, EF Core Migrations | `Database/Entities/*`, `AppDbContext.cs`, `Database/Migrations/*`, [`docs/ERD.md`](docs/ERD.md) | **Đáp ứng đầy đủ** | Dùng chung SQL Server (Local) và SQLite (Container Linux) với tự động điều chỉnh `RowVersion` cho SQLite |
| **4a / 4b. Phát triển theo mô hình MVC (8,5 điểm)** | Phân tách 3 tầng (`Database`, `Backend`, `Frontend`), `Areas` (`Staff`, `Admin`), Razor View Engine tùy biến, Validation tiếng Việt, Service Layer + DI + Repository/DbContext | `Backend/Controllers/*`, `Backend/Services/*`, `Frontend/Views/*` | **Đáp ứng đầy đủ** | Một số thao tác gửi email (như Quên mật khẩu) đang ghi link đặt lại ra log ở môi trường `Development`, chưa gắn máy chủ gửi mail SMTP thật |
| **4c. RESTful API & Frontend (10 điểm)** | Bộ RESTful API chuẩn `/api/v1/*` (`GET/POST/PUT/PATCH/DELETE`), xác thực JWT Bearer, Swagger UI (`/swagger`), Frontend gọi API (`fetch`) cho lọc thực đơn, gợi ý, chat, bản đồ 3D, kiểm tra trạng thái SePay | `Backend/Controllers/Api/*`, `Program.cs` (`/swagger`), `Menu.cshtml`, `Detail.cshtml`, `Reservation.cshtml` | **Đáp ứng ở mức Hybrid MVC + API** | Frontend dùng **Razor MVC + ES Module Vanilla JS** tiêu thụ RESTful API thay vì tách thành dự án SPA độc lập (*React / Angular / Vue*). Ngoài ra trên Render bản miễn phí dùng SQLite nên dữ liệu phát sinh mới sẽ reset khi container khởi động lại |
| **Điểm cộng (+1 điểm): Mô hình Học máy (ML)** | Tích hợp 3 mô hình thật bằng **ML.NET**: Dự báo doanh thu (`ForecastBySsa`), Gợi ý món (`MatrixFactorization`), Phân loại ý định Chatbot (`SdcaMaximumEntropy`), có nút Retrain ở Admin & Unit Test riêng | `MlPredictionService.cs`, `MlApiController.cs`, `MlPredictionServiceTests.cs`, `Admin/Dashboard/Index.cshtml` | **Đáp ứng đầy đủ** | Chất lượng gợi ý và dự báo phụ thuộc vào lượng lịch sử đơn hàng; ở môi trường trống ban đầu chạy trên tập dữ liệu khởi tạo (`DbInitializer`) |
| **Bảo mật, Kiểm thử & Triển khai** | Phân quyền `Admin`/`Staff`/`Customer`, ẩn dữ liệu bàn nhạy cảm (`PublicTable3DDto`), `ForwardedHeaders` HTTPS, SePay Webhook chống trùng, **24/24** xUnit tests + Docker/Render live | `Permissions.cs`, `ForwardedHeadersConfigurator.cs`, `SePayPaymentService.cs`, `tests/CoffeeShop.Tests/*`, `Dockerfile` | **Đáp ứng tốt** | Đã có Unit Test, Regression Test và kiểm thử trình duyệt Desktop/Mobile cục bộ; chưa có bộ test tải lớn (Load Test) |

---

## 9. Hình ảnh minh họa

| Trang chủ Desktop & Không gian 3D | Trang Thực đơn (`"Thêm vào giỏ"`) |
| :---: | :---: |
| ![Trang chủ Desktop](docs/screenshots/home-desktop.png) | ![Thực đơn Desktop](docs/screenshots/menu-desktop.png) |
| **Giỏ hàng & Tính giá tự động** | **Đặt bàn 3D theo khung giờ** |
| ![Giỏ hàng Desktop](docs/screenshots/cart-desktop.png) | ![Đặt bàn 3D Desktop](docs/screenshots/reservation-3d-desktop.png) |
| **Chế độ Sơ đồ 2D dự phòng (khi tắt WebGL)** | **Trợ lý tư vấn khách hàng** |
| ![Đặt bàn 2D Fallback](docs/screenshots/reservation-2d-fallback.png) | ![Chatbot Desktop](docs/screenshots/chatbot-desktop.png) |

**Giao diện di động (Mobile `390×844` không tràn ngang):**

![Trang chủ Mobile](docs/screenshots/home-mobile.png)

---

## 10. Hướng dẫn cài đặt, kiểm thử & triển khai

### 10.1. Yêu cầu môi trường (Local)

- **.NET SDK:** `.NET 10.0` trở lên.
- **Cơ sở dữ liệu:** Microsoft SQL Server (hoặc LocalDB), hoặc để SQLite khi chạy Docker Linux.
- **Không cần Node.js hay CDN ngoài để chạy UI:** Toàn bộ thư viện Frontend đã nằm sẵn trong `Frontend/wwwroot/lib/`.

### 10.2. Chạy dự án trên máy cá nhân (Windows + SQL Server)

1. Kiểm tra chuỗi kết nối `ConnectionStrings:DefaultConnection` trong `appsettings.Development.json` sao cho khớp tên máy chủ SQL Server của bạn.
2. Áp dụng Migration và chạy ứng dụng (tự động nạp dữ liệu khởi tạo khi DB trống ở môi trường `Development`):

```powershell
dotnet restore CoffeeShop.slnx
dotnet ef database update
dotnet run --urls "http://localhost:5099" --environment Development
```

3. Mở trình duyệt tại `http://localhost:5099` (tài liệu API tại `http://localhost:5099/swagger`).

### 10.3. Chạy bộ kiểm thử tự động (24/24 Unit & Regression Tests)

```powershell
dotnet test CoffeeShop.slnx
```

Bộ kiểm thử gồm 4 nhóm: `CoreBusinessRulesTests` (`8`), `MlPredictionServiceTests` (`5`), `SePayPaymentServiceTests` (`6`) và `SecurityAndUxRegressionTests` (`5`).

### 10.4. Tài khoản dùng thử (chỉ khởi tạo ở môi trường `Development`)

| Vai trò | Email đăng nhập | Mật khẩu | Phạm vi truy cập |
|---|---|---|---|
| **Admin (Quản trị viên)** | `admin@coffee.local` | `Admin@123` | Toàn quyền hệ thống (`/admin/dashboard`) |
| **Staff 1 (Thu ngân / Pha chế)** | `staff@coffee.local` | `Staff@123` | Vận hành quầy POS, đơn hàng, bàn, ca trực (`/staff/dashboard`) |
| **Staff 2 (Phục vụ)** | `staff2@coffee.local` | `Staff@123` | Phục vụ & kiểm thử phân quyền (`/staff/dashboard`) |
| **Customer (Khách hàng)** | `customer@coffee.local` | `Customer@123` | Đặt món, đặt bàn, theo dõi đơn (`/orders`, `/account`) |

### 10.5. Chạy bằng Docker / Cấu hình SePay trên Render

```bash
docker build -t datmoc-coffee .
docker run -p 8080:8080 \
  -e ASPNETCORE_ENVIRONMENT=Development \
  -e SePay__ApiKey="<KHOA_BI_MAT_CUA_BAN>" \
  datmoc-coffee
```

Khi triển khai trên **Render** và nối **SePay (`my.sepay.vn`)**:
1. Đặt biến môi trường trên Render: `SePay__ApiKey=<KHOA_BI_MAT_CUA_BAN>` *(tuyệt đối không lưu khóa thật lên Git)*.
2. Trên `my.sepay.vn → Tích hợp WebHooks`: trỏ về `https://<ten-mien-cua-ban>/api/webhooks/sepay`, sự kiện **Có tiền vào**, kiểu chứng thực **API Key** khớp với `SePay__ApiKey`, định dạng `application/json`.
3. Lưu ý với **VietinBank** trên SePay: nội dung chuyển khoản phải bắt đầu bằng tiền tố **`SEVQR`** (hệ thống đã tự động sinh `SEVQR CF...`).

---

## Tài liệu kỹ thuật chi tiết (`docs/`)

- [`docs/ERD.md`](docs/ERD.md) — Chi tiết thực thể, khóa ngoại và chỉ mục cơ sở dữ liệu.
- [`docs/PERMISSIONS.md`](docs/PERMISSIONS.md) — Ma trận phân quyền theo vai trò và chính sách truy cập.
- [`docs/ASSUMPTIONS.md`](docs/ASSUMPTIONS.md) — Các giả định nghiệp vụ và tích hợp 3D.
- [`docs/IMAGE_CREDITS.md`](docs/IMAGE_CREDITS.md) — Nguồn tài nguyên hình ảnh và đồ họa trong dự án.
- [`docs/TEST_REPORT.md`](docs/TEST_REPORT.md) — Nhật ký kết quả kiểm thử ban đầu của hệ thống.
