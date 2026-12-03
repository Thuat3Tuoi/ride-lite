# RideLite

## 1. Giới thiệu dự án

RideLite là hệ thống backend cho ứng dụng đặt xe công nghệ (ride-hailing), được kiến trúc theo mô hình **Microservices** và tuân thủ nguyên lý **Clean Architecture** (Domain, Application, Infrastructure, Presentation) chạy trên nền tảng **.NET 10**.

Hệ thống bao gồm 3 dịch vụ nghiệp vụ độc lập, 1 cổng API Gateway và thư viện hạt nhân dùng chung:
- **ApiGateway** dùng YARP để định tuyến và kiểm tra JWT Bearer do Keycloak phát hành. Mỗi service kiểm tra vai trò và quyền trên tài nguyên nghiệp vụ.
- **Trip Service**: Quản lý thông tin hành khách (Rider), chu trình tạo và cập nhật trạng thái chuyến đi (Trip lifecycle: Requested, Accepted, DriverArrived, InProgress, Completed, Cancelled).
- **Matching & Pricing Service**: Quản lý tài xế (Driver), tìm kiếm tài xế lân cận theo vị trí GPS, gán cuốc (Assignment) và tính toán ước tính cước phí (Pricing).
- **Payment Service** thu cước chuyến bằng tiền mặt, SePay API v2 Sandbox hoặc SePay Payment Gateway Sandbox. Dịch vụ cũng có API quản lý hồ sơ hoàn tiền và bút toán.
- **SharedKernel**: Thư viện hạt nhân dùng chung định nghĩa lỗi tập trung (`ErrorCode`, `ErrorType`, `AppException`).

Các tài liệu dùng khi cài đặt và demo RideLite nằm trong [thư mục docs](docs/README.md).

- [Hướng dẫn cài đặt và cấu hình chi tiết](docs/HUONG_DAN_CAI_DAT.md): Chuẩn bị môi trường, cơ sở dữ liệu và chạy toàn bộ dịch vụ.
- [Sơ đồ kiến trúc và vòng đời chuyến](docs/KIEN_TRUC_VA_VONG_DOI_CHUYEN.md)
- [Kịch bản demo đặt xe, thu tiền và thanh toán lại](docs/KICH_BAN_DAT_XE_VA_THANH_TOAN.md)
- [Đặc tả yêu cầu môn học (PDF)](docs/RideLite-KienTrucPhanMem.pdf): Tài liệu gốc môn Kiến trúc Phần mềm (SGU).

---

## 2. Cấu trúc thư mục

```text
ride-lite/
├── backend/
│   ├── RideLite.slnx                                   # Tập hợp toàn bộ dự án backend
│   ├── global.json                                     # Phiên bản .NET SDK (10.0.401+)
│   ├── dotnet-tools.json                               # Khai báo công cụ dotnet-ef (v10.0.14)
│   ├── src/
│   │   ├── BuildingBlocks/
│   │   │   └── SharedKernel/                           # Lớp dùng chung: Xử lý ngoại lệ chuẩn hóa
│   │   ├── Gateway/
│   │   │   └── ApiGateway/                             # API Gateway YARP (Port 5000)
│   │   └── Services/
│   │       ├── Trip/                                   # Dịch vụ Chuyến đi (Port 5001)
│   │       ├── MatchingPricing/                        # Dịch vụ Ghép tài xế & Giá (Port 5002)
│   │       └── Payment/                                # Dịch vụ Thanh toán & Hoàn tiền (Port 5003)
│   └── tests/                                          # Các dự án kiểm thử xUnit
├── postman/
│   ├── RideLite_Backend.postman_collection.json        # Collection tổng hợp qua Gateway
│   └── SePay_Sandbox_Void.postman_collection.json      # Kiểm tra luồng void thẻ Sandbox
├── docs/                                               # Thư mục chứa toàn bộ văn bản và tài liệu dự án
│   ├── README.md                                       # Danh mục và tóm tắt tài liệu
│   ├── API-PRESERVE-PATH.md                            # Bảng định tuyến qua Gateway
│   ├── HUONG_DAN_CAI_DAT.md                            # Hướng dẫn cài đặt & cấu hình chi tiết
│   ├── KICH_BAN_DAT_XE_VA_THANH_TOAN.md                # Demo qua Postman
│   ├── KIEN_TRUC_VA_VONG_DOI_CHUYEN.md                 # Kiến trúc và trạng thái chuyến
│   └── RideLite-KienTrucPhanMem.pdf                   # Đề tài môn học Kiến trúc Phần mềm (SGU)
└── README.md                                           # Giới thiệu tổng quan dự án
```

---

## 3. Yêu cầu hệ thống

- **Hệ điều hành**: Linux (Bash), macOS, hoặc Windows (Git Bash).
- **.NET SDK**: Phiên bản **10.0.401** trở lên (nhánh `.NET 10.0` theo `global.json`).
- **PostgreSQL**: Phiên bản 15.x / 16.x cài trên máy (cổng mặc định `5432`).
- **Git** & **Postman**: Lấy mã nguồn và kiểm thử API nghiệp vụ.

---

## 4. Khởi chạy nhanh bằng Docker Compose (Khuyên dùng)

Hệ thống đã được đóng gói container hóa toàn bộ bằng Dockerfile đa tầng và cấu hình sẵn Docker Compose.

```bash
# 1. Từ thư mục gốc, tạo .env cho lần cài đầu
test -f .env || cp .env.example .env

# Điền mật khẩu PostgreSQL, RabbitMQ, mật khẩu riêng của ba service và cấu hình Keycloak trong .env

# 2. Khởi chạy toàn bộ hệ thống (PostgreSQL PostGIS, Mailpit, 3 Services, API Gateway)
docker compose up -d --build

# 3. Kiểm tra danh sách container
docker compose ps
```

Compose chỉ mở cổng PostgreSQL trên loopback. Volume mới tự cấp ba tài khoản runtime. Với volume đã có dữ liệu, cài quyền cho các tài khoản trước khi khởi động lại các service. [Nâng cấp volume PostgreSQL](docs/HUONG_DAN_CAI_DAT.md#nâng-cấp-volume-postgresql)

---

## 5. Hướng dẫn cài đặt thủ công (Không dùng Docker)

### Bước 1: Khởi động PostgreSQL và tạo 3 Cơ sở dữ liệu
Đăng nhập PostgreSQL bằng tài khoản quản trị rồi tạo ba database.

```sql
CREATE DATABASE ridelite_trip;
CREATE DATABASE ridelite_matching_pricing;
CREATE DATABASE ridelite_payment;
```

Kết nối vào `ridelite_matching_pricing` và chạy `CREATE EXTENSION IF NOT EXISTS postgis;` trước khi áp dụng migration. Bổ sung các dòng cho ba tài khoản runtime vào đầu tệp `pg_hba.conf` của máy và nạp lại cấu hình. [Cấu hình database cục bộ](docs/HUONG_DAN_CAI_DAT.md#cấu-hình-tài-khoản-database) · [Mẫu quy tắc pg_hba.conf](docker/postgres/pg_hba.conf)

### Bước 2: Khôi phục công cụ và gói phụ thuộc
Chuyển vào thư mục `backend/`:
```bash
cd backend
dotnet tool restore
dotnet restore RideLite.slnx
```

### Bước 3: Áp dụng Migration vào Cơ sở dữ liệu
Từ thư mục `backend/`, nạp mật khẩu quản trị vào `PGPASSWORD` rồi chạy migration cho ba service. Đặt `PGPORT` theo cổng PostgreSQL trên máy host.
```bash
# 1. Trip Service
ConnectionStrings__Database="Host=127.0.0.1;Port=${PGPORT:-5432};Database=ridelite_trip;Username=${POSTGRES_USER:-postgres}" \
dotnet ef database update --project src/Services/Trip/Trip.Infrastructure/Trip.Infrastructure.csproj --startup-project src/Services/Trip/Trip.Presentation/Trip.Presentation.csproj

# 2. Matching & Pricing Service
ConnectionStrings__Database="Host=127.0.0.1;Port=${PGPORT:-5432};Database=ridelite_matching_pricing;Username=${POSTGRES_USER:-postgres}" \
dotnet ef database update --project src/Services/MatchingPricing/MatchingPricing.Infrastructure/MatchingPricing.Infrastructure.csproj --startup-project src/Services/MatchingPricing/MatchingPricing.Presentation/MatchingPricing.Presentation.csproj

# 3. Payment Service
ConnectionStrings__Database="Host=127.0.0.1;Port=${PGPORT:-5432};Database=ridelite_payment;Username=${POSTGRES_USER:-postgres}" \
dotnet ef database update --project src/Services/Payment/Payment.Infrastructure/Payment.Infrastructure.csproj --startup-project src/Services/Payment/Payment.Presentation/Payment.Presentation.csproj
```

Sau migration, nạp ba mật khẩu runtime và chạy `PGHOST=127.0.0.1 bash ../docker/postgres/configure-roles.sh` bằng tài khoản quản trị. [Cách cấp quyền và bảng ánh xạ tài khoản](docs/HUONG_DAN_CAI_DAT.md#cấu-hình-tài-khoản-database)

### Bước 4: Biên dịch mã nguồn
```bash
dotnet build RideLite.slnx --no-restore
```

---

## 6. Khởi chạy thủ công từng dịch vụ (Terminal riêng lẻ)

Mở **4 terminal riêng biệt** tại thư mục `backend/`. Trong mỗi terminal service, nạp mật khẩu của tài khoản runtime từ cấu hình riêng và đặt `ConnectionStrings__Database` cùng `PGPASSWORD`. [Bảng tài khoản runtime](docs/HUONG_DAN_CAI_DAT.md#cấu-hình-tài-khoản-database)

```bash
# Terminal 1: Trip Service
export ConnectionStrings__Database="Host=127.0.0.1;Port=${PGPORT:-5432};Database=ridelite_trip;Username=ridelite_trip_app"
export PGPASSWORD="$TRIP_DB_PASSWORD"
dotnet run --project src/Services/Trip/Trip.Presentation/Trip.Presentation.csproj --launch-profile http

# Terminal 2: MatchingPricing Service
export ConnectionStrings__Database="Host=127.0.0.1;Port=${PGPORT:-5432};Database=ridelite_matching_pricing;Username=ridelite_matching_pricing_app"
export PGPASSWORD="$MATCHING_DB_PASSWORD"
dotnet run --project src/Services/MatchingPricing/MatchingPricing.Presentation/MatchingPricing.Presentation.csproj --launch-profile http

# Terminal 3: Payment Service
export ConnectionStrings__Database="Host=127.0.0.1;Port=${PGPORT:-5432};Database=ridelite_payment;Username=ridelite_payment_app"
export PGPASSWORD="$PAYMENT_DB_PASSWORD"
dotnet run --project src/Services/Payment/Payment.Presentation/Payment.Presentation.csproj --launch-profile http

# Terminal 4: ApiGateway
dotnet run --project src/Gateway/ApiGateway/ApiGateway.csproj --launch-profile http
```

### Bảng đối chiếu cổng và Health Check:

| Dịch vụ | Cổng | URL Kiểm tra (Health Check) | Kết quả mong đợi |
| :--- | :--- | :--- | :--- |
| **ApiGateway** | `5000` | <http://localhost:5000/api/health> | `{"status":"apigateway active"}` |
| **Trip** | `5001` | <http://localhost:5001/health> | `{"status":"trip-service active"}` |
| **MatchingPricing** | `5002` | <http://localhost:5002/health> | `{"status":"matchingpricing-service active"}` |
| **Payment** | `5003` | <http://localhost:5003/health> | `{"status":"payment-service active"}` |

### Tài liệu OpenAPI & Postman:
- **OpenAPI JSON**: Truy cập `<service-url>/openapi/v1.json` khi chạy ở profile `http` (môi trường Development).
- **API công khai** dùng prefix `/api` khi gọi Gateway. Gateway bỏ prefix trước khi chuyển request xuống service. [Bảng định tuyến API RideLite](docs/API-PRESERVE-PATH.md)
- **Postman Collections** nằm trong thư mục `postman/`.
  - `RideLite_Backend.postman_collection.json`: Bộ sưu tập **HỢP NHẤT** toàn bộ 4 dịch vụ (Gateway & Health Checks, Trip, Matching-Pricing, Payment) với biến `baseUrl` mặc định là `http://localhost:5000` (API Gateway).
- Đăng nhập Keycloak bằng Authorization Code với PKCE, rồi đặt access token vào biến `accessToken` của Postman. [Cấu hình JWT và kiểm tra Gateway](docs/HUONG_DAN_CAI_DAT.md#cấu-hình-jwt-cho-api-gateway)

---

### Điều phối tài xế và báo giá chuyến

MatchingPricing dùng PostGIS để lấy tài xế `available` có vị trí cập nhật trong 60 phút. PostgreSQL lọc bán kính bằng `ST_DWithin` trên chỉ mục GiST, sắp theo khoảng cách rồi theo ID và áp dụng `LIMIT`. Truy vấn loại các tài xế đã được mời cho chuyến trước khi chọn người kế tiếp. [Tài liệu PostGIS](https://postgis.net/docs/ST_DWithin.html)

Lời mời mặc định có hiệu lực 30 giây. MatchingPricing quét lời mời hết hạn mỗi 2 giây (`DriverMatching__OfferExpiryPollIntervalSeconds`). Lời mời hết hạn hoặc bị từ chối đều tính vào cùng giới hạn `DriverMatching__MaxRetries`. Giá trị mặc định `3` cho phép tối đa 4 lời mời trong luồng tự động, gồm lần đầu. Khi hết lượt hoặc hết tài xế phù hợp, chuyến chuyển sang `NO_DRIVER_FOUND`. Tài xế phản hồi muộn nhận `409` mã `3021`. Với chuyến đang tìm tài xế có lời mời đã hết hạn từ trước khi cập nhật, Rider có thể gọi lại `confirm-quote` để tiếp tục điều phối.

`POST /api/trip-quotes` trả `estimatedFare` và `pricingMethod`. MatchingPricing chọn chiến lược theo số tài xế đủ điều kiện trong bán kính 10 km quanh điểm đón.

| Số tài xế theo cấu hình mặc định | Chiến lược | Hệ số |
| --- | --- | --- |
| 0 hoặc 2–4 | `Regular` | ×1 |
| 1 | `Surge` | ×1,5 |
| Từ 5 | `Discounted` | ×0,8 |

Cấu hình ngưỡng bằng `Pricing__SurgeMaxNearbyDrivers` và `Pricing__DiscountMinNearbyDrivers` trên MatchingPricing. Đặt ngưỡng surge bằng 0 để tắt phụ thu theo nguồn cung.

`POST /api/trips` lưu chuyến ở `REQUESTED` trước khi gọi MatchingPricing. Nếu chưa lấy được cước, API trả `201` cùng mã chuyến, `quotePending: true` và `cost: null`. Gọi `POST /api/trips/{id}/retry-quote` để lấy cước cho chuyến đã lưu. API trả `503` mã `1008` nếu MatchingPricing vẫn gián đoạn và trả `200` cùng cước đã lưu khi thành công. Rider xem cước rồi gọi `POST /api/trips/{id}/confirm-quote`. Nếu chuyến vẫn đang chờ cước, `confirm-quote` trả `409` mã `1018`.

Khi tạo chuyến từ màn hình báo giá, gửi cùng tọa độ và cặp `expectedFare`, `expectedPricingMethod` lấy từ kết quả xem trước. Nếu cước hoặc phương thức đã đổi, Trip trả `409` mã `1015` cùng `tripId` và cước mới đã lưu. Rider dùng mã đó để xem và xác nhận cước mới. `autoConfirmQuote` chỉ áp dụng khi yêu cầu tạo chuyến lấy được cước ngay và cước khớp với kỳ vọng, nếu Rider có gửi kỳ vọng. Sau khi trả khách, Payment thu theo cước đã xác nhận. Áp dụng migration Trip `AllowPendingTripQuote` theo mục 5 cho database hiện có.

## 7. Thanh toán tiền mặt và SePay Sandbox

Áp dụng [migration Payment ở mục 5, bước 3](#bước-3-áp-dụng-migration-vào-cơ-sở-dữ-liệu) cho database đã có. API `GET /api/payment-methods` trả về các phương thức khả dụng theo cấu hình.

| Phương thức | Mã gửi trong `paymentMethod` |
| --- | --- |
| Tiền mặt | `CASH` |
| QR chuyển khoản VietQR qua SePay API v2 khi đã cấu hình | `BANK_TRANSFER` |
| Thẻ quốc tế qua SePay, gồm Visa, Mastercard và JCB | `CARD` |
| QR NAPAS (VietQRPay) qua SePay | `NAPAS_BANK_TRANSFER` |

Tiền mặt có sẵn mặc định. Khi đủ cấu hình v2, khoản thu `BANK_TRANSFER` mới dùng tài khoản ảo (VA) theo đơn và lưu `providerCode=SEPAY_V2`. Môi trường chỉ cấu hình merchant v1 tiếp tục mở chuyển khoản theo luồng cũ. `CARD`, `NAPAS_BANK_TRANSFER` và những khoản đã tạo qua Cổng thanh toán giữ `providerCode=SEPAY` cùng hợp đồng checkout và IPN v1. [SePay API v2](https://developer.sepay.vn/vi/sepay-api/v2/gioi-thieu) · [Cổng thanh toán](https://developer.sepay.vn/vi/cong-thanh-toan/API/don-hang/form-thanh-toan)

Trong Postman, mở thư mục **07. SePay Sandbox**, điền `sepayTripId` của chuyến đang ở `IN_PROGRESS`, rồi chọn một request trả khách theo phương thức cần thử. Chạy **Tra cứu checkout SePay** để lưu link checkout và ID giao dịch. [Collection tổng hợp](postman/RideLite_Backend.postman_collection.json)

Migration lưu mã phương thức và mã nhà cung cấp trên từng giao dịch rồi xóa `payment_methods`, `payment_options` và `payment_providers`. Client cũ cần chuyển từ `paymentOptionId` sang `paymentMethod` và bỏ `providerId`. Migration xóa danh mục hỗ trợ nâng cấp một chiều. [Các phương thức SePay hỗ trợ](https://developer.sepay.vn/vi/cong-thanh-toan/gioi-thieu)

| Biến trong `.env` của Docker Compose | Biến khi chạy Payment trực tiếp | Giá trị |
| --- | --- | --- |
| `SEPAY_V2_SANDBOX_API_TOKEN` | `Checkout__V2ApiToken` | Bearer token từ API Access trong SePay Test mode |
| `SEPAY_V2_SANDBOX_BANK_ACCOUNT_ID` | `Checkout__V2BankAccountId` | UUID tài khoản hỗ trợ VA theo đơn hàng, lấy từ `GET /v2/bank-accounts` |
| `SEPAY_V2_SANDBOX_WEBHOOK_SECRET` | `Checkout__V2WebhookSecret` | Khóa HMAC-SHA256 của webhook chuyển khoản Test mode |
| `SEPAY_V2_SANDBOX_TERMINAL_ID` | `Checkout__V2TerminalId` | Terminal ID gốc nếu dùng Vietcombank |
| `SEPAY_V2_SANDBOX_VA_PREFIX` | `Checkout__V2VaPrefix` | Tiền tố VA nếu dùng Sacombank |
| `SEPAY_SANDBOX_MERCHANT_ID` | `Checkout__MerchantId` | Merchant ID trong Cổng thanh toán Sandbox |
| `SEPAY_SANDBOX_SECRET_KEY` | `Checkout__MerchantSecretKey` | Secret Key của đơn vị Sandbox, dùng ký form checkout |
| `SEPAY_SANDBOX_IPN_SECRET_KEY` | `Checkout__IpnSecretKey` | Secret Key do bạn đặt trong cấu hình IPN của SePay |
| `SEPAY_SANDBOX_PUBLIC_BASE_URL` | `Checkout__PublicBaseUrl` | Địa chỉ gốc công khai của Gateway, ví dụ `https://ridelite.example.com` |

Cấu hình webhook Test mode nhận tiền vào cho tài khoản đã chọn, gửi JSON qua HMAC-SHA256 vào `https://<gateway>/api/payment-notifications/sepay-v2`. Giữ tài khoản này cho đến khi đối soát xong các khoản thu đang chờ. Áp dụng migration Payment `AddSePayV2Checkout` cho PostgreSQL đã có dữ liệu. [Cấu hình Sandbox v2](https://developer.sepay.vn/vi/sepay-api/v2/sandbox) · [Xác thực webhook](https://developer.sepay.vn/vi/sepay-webhooks/xac-thuc)

Khi chạy trực tiếp với cổng khác mặc định, đặt `Services__MatchingPricingUrl` và `Services__PaymentUrl` trên Trip, `DriverMatching__TripServiceUrl` trên MatchingPricing và `Checkout__TripServiceUrl` trên Payment. Mặc định Trip dùng cổng `5001`, MatchingPricing dùng `5002` và Payment dùng `5003`.

1. Lấy phương thức đang khả dụng từ `GET /api/payment-methods`. Khi trả khách, gửi `POST /api/trips/{id}/dropoff` kèm `{"paymentMethod":"BANK_TRANSFER"}` hoặc mã phương thức đã chọn. Bỏ body để dùng tiền mặt (`CASH`).
2. Trip lưu `PAYMENT_PENDING` và sự kiện `trip.payment-requested` cùng lúc. `dropoff` trả `202 Accepted` với header `Location` khi đang chờ Payment. Gọi `GET /api/trips/{id}/payment-retry` để lấy `paymentId` và `checkoutUrl` khi Payment xử lý sự kiện xong.
3. Với **tiền mặt**, sau khi đã thu tiền, dùng token vai trò `operator` gọi `POST /api/payments/{paymentId}/confirm-cash` qua Gateway.
4. Gửi `GET` tới `checkoutUrl` với token RideLite. Trong Postman dùng **Mở checkout SePay**, lưu HTML và mở bằng trình duyệt. Với v2, trang hiển thị QR và số VA. Với v1, trang gửi form đến Cổng thanh toán Sandbox.
5. Với v2, mô phỏng giao dịch tiền vào VA trong Test mode hoặc quét QR khi chạy luồng được cấp tài khoản tương ứng. Chuyển đúng cước trong một giao dịch. RideLite dùng webhook và tra lại giao dịch, tài khoản, VA và trạng thái đơn qua v2 trước khi ghi sổ. Tiền thiếu, thừa hoặc chia nhiều giao dịch cần đối soát ngoại lệ. Với v1, RideLite nhận IPN `ORDER_PAID`. Kiểm tra kết quả bằng `GET /api/payments/{id}` và `GET /api/trips/{id}`. [Mô phỏng giao dịch](https://developer.sepay.vn/vi/tien-ich-khac/test-mode/mo-phong-giao-dich)
6. Khi xác nhận thu, Payment ghi bút toán, sự kiện `payment.settled` và công việc đồng bộ `mark-paid` trong cùng transaction. Trip nhận xác nhận, chuyển thẳng sang `COMPLETED` và xếp lịch trả tài xế về trạng thái khả dụng. Gọi `GET /api/trips/{id}` để kiểm tra `status`, `paymentId` và `completedAt`.

### Tài xế nhận cuốc tiếp theo

Matching giữ tài xế ở `busy` theo `tripId` từ lúc nhận cuốc đến khi Trip lưu `COMPLETED` hoặc `CANCELLED` theo quy tắc hủy hiện hành. Sau khi lưu, Trip gửi `tripId` nội bộ. Matching chỉ đưa tài xế về `available` nếu chuyến được báo vẫn là chuyến hiện tại của tài xế. Tài xế xuất hiện lại trong kết quả tìm cuốc khi đáp ứng điều kiện vị trí hiện hành.

Nếu Matching gián đoạn, Trip giữ thông báo trong database để worker gửi lại. Có thể đặt số lượt tối đa qua `DriverReleaseRetry__MaxAttempts` (mặc định 5). Nếu đã hết lượt, `POST /api/trips/{id}/complete` trên chuyến đã đóng có thể khởi động lại bước trả tài xế.

Với database đã có dữ liệu, áp dụng `TrackActiveDriverTrip` trên Matching trước khi chạy worker của Trip với migration `QueueTripDriverRelease`. Với tài xế cũ đang `busy`, Matching dùng lượt nhận cuốc gần nhất để điền chuyến hiện tại. Trip xếp thông báo cho các chuyến cũ đã đóng hoặc đã hủy có tài xế.

Migration Trip `ClosePaidTrips` đóng các chuyến cũ ở `PAID` có mã và thời điểm thanh toán, đồng thời xếp lịch trả tài xế. Áp dụng migration theo mục 5 khi nâng cấp database hiện có.

### Retry Payment–Trip

- Payment dùng ID của sự kiện làm khóa chống trùng và dùng lại giao dịch đang chờ hoặc đã thu nếu chuyến, phương thức và số tiền khớp.
- Chủ chuyến và operator tra cứu checkout qua `GET /api/trips/{id}/payment-retry`. Nếu RabbitMQ đưa yêu cầu vào `ridelite.payment.dead`, chuyến vẫn chờ thu. Sau khi xử lý nguyên nhân, gọi `POST /api/trips/{id}/retry-payment` để phát lại cùng sự kiện. Nếu Payment từ chối vì lỗi nghiệp vụ, chuyến chuyển `PAYMENT_FAILED` và API retry tạo yêu cầu mới với phương thức đã lưu.
- Operator tra cứu công việc đồng bộ thu qua `GET /api/payments/{id}/trip-sync` và mở đợt thử mới qua `POST /api/payments/{id}/trip-sync/retry`. Worker này mặc định có tối đa 5 lượt mỗi đợt và dùng cấu hình `PaymentRetry` của Payment.
- Với database hiện có, dừng bản Trip cũ và áp dụng `QueueTripPaymentRequests` theo mục 5. Khởi động Payment mới trước Trip mới để Payment nhận được sự kiện checkout. Migration đưa các yêu cầu checkout chưa có kết quả vào outbox với cùng ID lần thử. Database mới từ Compose đã có migration này.

API `cancel` của Payment hỗ trợ hủy giao dịch tiền mặt đang chờ thu. Hóa đơn SePay có thể vẫn thanh toán được tại cổng nên API trả `409` nếu yêu cầu hủy tại RideLite. Gọi lại `checkoutUrl` với Bearer để tiếp tục thanh toán giao dịch đang chờ.

Chuyến cũ đã ở `PAYMENT_PENDING` trước migration có thể tiếp tục qua `POST /api/payments` với `tripId`, `paymentMethod` và `amount` bằng cước chuyến.

### Xác nhận hoàn tiền

Operator tạo hồ sơ qua `POST /api/refunds` và chuyển sang `Processing` qua `POST /api/refunds/{id}/process`. Payment kiểm tra giao dịch gốc ở `Succeeded` và trừ các khoản hoàn đang chờ, đang xử lý hoặc đã thành công khỏi số dư có thể hoàn.

- **Tiền mặt**. Sau khi giao lại tiền, operator gọi `POST /api/refunds/{id}/complete` với mã biên nhận trong trường `providerRefundId`. Payment lưu mã, danh tính operator và nguồn `OperatorCashReceipt`.
- **Thẻ SePay Sandbox**. Operator thực hiện void toàn bộ giao dịch đã thu trước khi quyết toán qua SePay, rồi gọi `POST /api/refunds/{id}/confirm-sepay-void`. Payment tra cứu SePay, đối chiếu đơn, giao dịch gốc, mã giao dịch đảo và số tiền. Khi có giao dịch đảo được duyệt, Payment lưu mã trả về và nguồn `SePayCardVoid`. Nếu SePay chưa xác nhận, API trả `409` và giữ hồ sơ ở `Processing`. [Collection Postman cho luồng void thẻ](postman/SePay_Sandbox_Void.postman_collection.json) · [API void thẻ SePay](https://developer.sepay.vn/vi/cong-thanh-toan/API/giao-dich/huy-giao-dich) · [API chi tiết đơn](https://developer.sepay.vn/vi/cong-thanh-toan/API/don-hang/chi-tiet-don-hang)
- **Hoàn QR chuyển khoản v2**. Operator gọi `POST /api/refunds/{id}/reconcile-sepay-v2` sau khi hồ sơ vào `Processing`. Lần đầu gửi lệnh hoàn với khóa chống trùng cố định. HTTP `202` nghĩa là chờ kết quả. Gọi lại cùng endpoint để tra cứu lệnh đã lưu. Khi SePay xác nhận `succeeded`, Payment ghi bút toán đảo. Nếu kết quả xác minh là `failed` hoặc `rejected`, hồ sơ chuyển `Failed` và Payment gửi kết quả về Trip. SePay giới hạn hoàn tiền ngoài Sandbox cho tài khoản VietinBank doanh nghiệp đã được cấp quyền. [API hoàn theo đơn hàng](https://developer.sepay.vn/vi/sepay-api/v2/hoan-tien/hoan-tien-don-hang)
- **Hoàn online theo chứng từ**. Sau khi ngân hàng hoặc đơn vị xử lý đã hoàn tiền và operator đã đối chiếu chứng từ ghi nợ với khoản hoàn, gọi `POST /api/refunds/{id}/confirm-settlement-receipt`. Body gồm số hóa đơn thu gốc, số tiền hoàn, tiền tệ và mã tham chiếu riêng của giao dịch hoàn. Ví dụ dưới đây minh họa hoàn một phần bằng VND.

```json
{
  "invoiceNumber": "RID-example",
  "amount": 25000,
  "currency": "VND",
  "receiptReference": "BANK-DEBIT-341"
}
```

Payment lưu mã chứng từ, danh tính operator và nguồn `OperatorSettlementReceipt`. Một chứng từ dùng cho một hồ sơ. Gửi lại đúng chứng từ cho cùng hồ sơ trả kết quả đã lưu. Luồng áp dụng cho các khoản thu Cổng thanh toán v1 có chứng từ hoàn riêng. Xác nhận này ghi nhận khoản tiền đã hoàn bên ngoài. Để xác minh giao dịch void do chính SePay thực hiện, dùng `confirm-sepay-void` ở trên.

Khi xác nhận thành công, Payment lưu trạng thái và bút toán trong cùng một transaction. Bút toán hoàn đảo cặp tài khoản của bút toán thu gốc theo số tiền đã hoàn. Với database có sẵn, áp dụng migration `RecordSePayReconciliation` theo mục 5.

Tra cứu bằng `GET /api/payment-ledger-entries?paymentId={id}` hoặc `GET /api/refund-ledger-entries?refundId={id}`. Hai API POST sổ cái cũ trả `200` cùng bút toán đã ghi nếu số tiền, tài khoản và tham chiếu khớp. Nếu chưa có bút toán, API trả `404`. Nếu thông tin khác với bút toán đã ghi, API trả `409`.

Khi nâng cấp database đã có dữ liệu, dừng các tiến trình ghi vào Payment trước khi áp dụng `ReconcileSettlementLedger`. Migration giữ ID nhỏ nhất của các bút toán trùng khớp, bổ sung bút toán từ các giao dịch thành công có biên nhận và tạo unique index cho `EntryRef`. Nếu gặp số tiền hoặc tài khoản mâu thuẫn, migration trả mã `PAYMENT:<id>` hay `REFUND:<id>` và hoàn tác toàn bộ. Đối chiếu mã đó với biên nhận trước khi chạy lại migration.

Trong **Cổng thanh toán → Cấu hình → IPN** của Sandbox, chọn kiểu xác thực **Secret Key** và đặt IPN URL là `https://<gateway>/api/payment-notifications/sepay`. Với Compose mặc định, chạy `ngrok http 5000` để đường dẫn `/api/payment-notifications/sepay` đi qua Gateway. Nếu đã đổi `GATEWAY_PORT`, dùng cổng đã cấu hình. Khóa tại đây được gửi qua `X-Secret-Key`. Tham khảo [SePay Sandbox](https://developer.sepay.vn/vi/cong-thanh-toan/sandbox) và [IPN Cổng thanh toán](https://developer.sepay.vn/vi/cong-thanh-toan/IPN).

### Sự kiện RabbitMQ, bồi thường và quan sát

Compose chạy RabbitMQ, OpenTelemetry Collector, Loki, Jaeger và Prometheus. Với volume PostgreSQL đã có dữ liệu, áp dụng migration `AddRideEventDelivery` trên cả ba database trước khi khởi động service mới. Khi chạy riêng, cấu hình `RabbitMq__Host`, `RabbitMq__Username` và `RabbitMq__Password` cho Trip và Payment để xử lý checkout. Dùng `OTEL_EXPORTER_OTLP_ENDPOINT` để xuất telemetry.

| Sự kiện | Nơi ghi Outbox | Nơi xử lý |
| --- | --- | --- |
| `trip.accepted` | MatchingPricing, cùng cập nhật lời mời | Trip xác nhận tài xế |
| `trip.ride-completed`, `trip.ride-cancelled` | Trip, cùng cập nhật trạng thái chuyến | MatchingPricing trả tài xế về trạng thái khả dụng nếu vẫn giữ đúng chuyến |
| `trip.payment-requested` | Trip, cùng cập nhật trả khách hoặc thử lại | Payment mở checkout theo cước và phương thức đã lưu |
| `payment.checkout-opened`, `payment.checkout-rejected` | Payment, cùng transaction xử lý yêu cầu | Trip lưu kết quả để client tra cứu |
| `payment.settled` | Payment, cùng trạng thái thu và bút toán | Trip đóng chuyến hoặc mở bồi thường cho chuyến `CANCELLED` hay `NO_DRIVER_FOUND` đủ điều kiện |
| `trip.compensation-requested` | Trip, cùng yêu cầu bồi thường | Payment mở hồ sơ hoàn có khóa idempotency theo ID bồi thường |
| `payment.compensation-refund-opened`, `payment.compensation-refund-settled`, `payment.compensation-refund-failed` | Payment Outbox, cùng hồ sơ hoặc bút toán hoàn | Trip ghi nhận chờ xác nhận, hoàn đủ hoặc hoàn thất bại |

Worker chỉ ghi thời điểm phát sau publisher confirm. Consumer ghi ID vào Inbox cùng transaction xử lý rồi ACK. Mỗi lần xử lý có timeout 25 giây. Consumer chỉ thử lại lỗi tạm thời, tối đa 3 lần tính cả lần đầu. Trần chờ tăng gấp đôi từ 250 ms và jitter chọn ngẫu nhiên từ 50% đến 100% của trần ở từng lần. Lỗi cố định vào `ridelite.<service>.dead` ngay khi phát hiện. Lỗi tạm thời vào hàng đợi này sau khi hết lượt. Worker xác nhận bản sao trước khi ACK message gốc. Bản sao có header `x-ridelite-attempts` và `x-ridelite-failure` để tra cứu số lần xử lý và lý do. Sau khi xử lý nguyên nhân lỗi, có thể phát lại payload và Message ID ban đầu qua exchange `ridelite.events` với routing key của sự kiện. [Publisher confirms và ACK](https://www.rabbitmq.com/docs/confirms)

Saga tự mở hồ sơ bồi thường khi `payment.settled` xác nhận đã thu đúng cước cho chuyến `CANCELLED` hoặc `NO_DRIVER_FOUND` chưa ghi nhận thanh toán. Trip lưu hồ sơ và sự kiện yêu cầu hoàn trong cùng transaction xử lý. Thông báo lặp cho cùng giao dịch dùng chung hồ sơ. Lỗi tạm thời đi theo cơ chế thử lại của consumer.

Operator dùng `GET /api/trips/{id}/compensation` để theo dõi. Với chuyến đã thu đủ cước, operator cũng có thể mở hồ sơ bằng `POST` cùng đường dẫn. Gửi lại POST trả cùng hồ sơ và yêu cầu Payment đối chiếu lại nếu Saga đang chờ. Payment dùng lại các khoản đã hoàn hoặc đang giữ chỗ và chỉ mở hồ sơ mới cho phần chưa được giữ chỗ. Khi đủ tiền đã hoàn, Trip chuyển `Completed`. Khi đang chờ xác nhận tiền hoàn, Trip trả `AwaitingRefundEvidence` và ID hồ sơ. Nếu SePay v2 xác nhận khoản hoàn thất bại và vẫn còn tiền cần hoàn, Trip trả `Failed`, ID hồ sơ và `failedAt`. Operator có thể xử lý khoản hoàn thay thế qua API Payment. Khi tổng tiền hoàn đạt đủ cước, Saga chuyển `Completed`.

- [Jaeger](http://localhost:16686/search) hiển thị span HTTP và RabbitMQ. Tìm trong service tương ứng theo tag `ridelite.trip.id`, hoặc mở trace theo ID từ client. Bản Jaeger cục bộ dùng bộ nhớ.
- `ridelite:booking_success_ratio` chia số chuyến chuyển từ `SEARCHING_DRIVER` sang `DRIVER_ACCEPTED` cho tổng số chuyến rời `SEARCHING_DRIVER` bằng một trong ba kết quả `DRIVER_ACCEPTED`, `NO_DRIVER_FOUND` hoặc `CANCELLED`. Chuyến chờ giá, từ chối giá hoặc vẫn đang tìm tài xế nằm ngoài phép tính. Việc hủy sau khi tài xế đã nhận chuyến giữ nguyên kết quả ghép tài xế.
- `ridelite:payment_failure_ratio` chia số checkout bị từ chối qua RabbitMQ và số khoản thu chuyển sang `Failed` cho tổng số hai kết quả đó cộng với số khoản thu chuyển sang `Succeeded`. Một khoản thu qua tiền mặt hoặc SePay được tính thành công khi Payment đã lưu trạng thái cùng bút toán. Checkout đang chờ thu, khoản thu bị hủy và HTTP IPN không hợp lệ nằm ngoài phép tính. Yêu cầu được giao lại qua RabbitMQ dùng Inbox để tránh đếm lặp. Theo dõi thông điệp chuyển vào hàng đợi lỗi bằng chỉ số RabbitMQ.
- Hai tỷ lệ dùng số kết quả đã commit trong 15 phút. Prometheus để trống tỷ lệ khi mẫu số bằng 0. `ridelite:matching_duration_p95_seconds` và `ridelite:http_duration_p95_seconds` đo độ trễ p95 theo giây trong cùng cửa sổ. Dùng `rabbitmq_queue_messages` để xem độ sâu hàng đợi theo nhãn `queue`. [Prometheus](http://localhost:9090/query) · [RabbitMQ Prometheus](https://www.rabbitmq.com/docs/prometheus)

#### Liên kết log, trace và metric

Gateway, Trip, MatchingPricing và Payment gửi log HTTP theo mẫu route, phương thức và mã phản hồi. Log RabbitMQ ghi tên sự kiện, mã thông điệp và kết quả xử lý. Collector gửi log qua OTLP HTTP đến Loki, nơi `service_name` là nhãn truy vấn và `trace_id` cùng `span_id` là metadata. Prometheus thu exemplar từ các metric có mẫu gắn với span được thu thập, chẳng hạn histogram độ trễ HTTP. [OTLP trên Loki](https://grafana.com/docs/loki/latest/send-data/otel/) · [Exemplars trong Prometheus](https://prometheus.io/docs/prometheus/latest/feature_flags/#exemplars-storage)

Loki mặc định lắng nghe cục bộ tại `127.0.0.1:3100` và lưu log 7 ngày. Khi ổ chứa Docker volume vượt ngưỡng dung lượng ghi WAL, đặt `LOKI_DATA_DIR` trong `.env` thành đường dẫn tuyệt đối trên ổ còn trống. Thư mục cần cho phép UID `10001` ghi. Có thể đổi cổng bằng `LOKI_PORT`.

Gửi một request đi qua Gateway và Trip với cùng trace ID.

```bash
TRACE_ID="$(openssl rand -hex 16)"
SPAN_ID="$(openssl rand -hex 8)"
TRACE_START="$(date +%s)"
curl -fsS -H "traceparent: 00-${TRACE_ID}-${SPAN_ID}-01" http://localhost:5000/api/health/trips
```

Sau khoảng 10–15 giây để xuất và thu dữ liệu, dùng cùng trace ID để tìm log trong Loki, span trong Jaeger và exemplar trong Prometheus.

```bash
curl -fsSG http://localhost:3100/loki/api/v1/query_range \
  --data-urlencode "query={service_name=~\"ridelite-.+\"} | trace_id=\"${TRACE_ID}\"" \
  --data-urlencode "start=${TRACE_START}000000000"

curl -fsS "http://localhost:16686/api/traces/${TRACE_ID}"

curl -fsSG http://localhost:9090/api/v1/query_exemplars \
  --data-urlencode 'query=http_server_request_duration_seconds_bucket{service_name=~"ridelite-gateway|ridelite-trip"}' \
  --data-urlencode "start=${TRACE_START}" \
  --data-urlencode "end=$(date +%s)" |
  jq --arg trace "${TRACE_ID}" '.data[].exemplars[] | select(.labels.trace_id == $trace)'
```

## 8. Chạy bộ kiểm thử (Testing)

Chạy bộ unit test và integration test với SQLite in-memory.

```bash
cd backend
dotnet test --solution RideLite.slnx
```

---

## 9. Tài liệu chi tiết
Chi tiết về cấu hình nâng cao, đổi cổng, biến môi trường và xử lý lỗi cụ thể xem tại:
👉 [**Hướng dẫn cài đặt chi tiết (docs/HUONG_DAN_CAI_DAT.md)**](docs/HUONG_DAN_CAI_DAT.md)
