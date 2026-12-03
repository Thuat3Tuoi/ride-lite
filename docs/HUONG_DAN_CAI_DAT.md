# Hướng dẫn cài đặt và cấu hình RideLite (Backend)

Tài liệu này hướng dẫn chi tiết quy trình chuẩn bị môi trường, cấu hình cơ sở dữ liệu PostgreSQL cục bộ, chạy migration, khởi động các dịch vụ và thực thi kiểm thử cho toàn bộ hệ thống backend **RideLite**.

---

## 1. Tổng quan kiến trúc Backend

Hệ thống backend của RideLite được xây dựng theo kiến trúc **Microservices** và tuân theo nguyên lý **Clean Architecture** (Domain, Application, Infrastructure, Presentation), chạy trên nền tảng **.NET 10**.

### Cấu trúc dự án:

```text
ride-lite/
├── backend/
│   ├── RideLite.slnx                                   # Solution chứa toàn bộ dự án backend
│   ├── global.json                                     # Định nghĩa phiên bản .NET SDK (10.0.401+)
│   ├── dotnet-tools.json                               # Định nghĩa công cụ EF Core CLI (dotnet-ef)
│   ├── src/
│   │   ├── BuildingBlocks/
│   │   │   └── SharedKernel/                           # Lớp dùng chung: Xử lý ngoại lệ, mã lỗi tập trung
│   │   ├── Gateway/
│   │   │   └── ApiGateway/                             # API Gateway YARP Reverse Proxy (Port 5000)
│   │   └── Services/
│   │       ├── Trip/                                   # Dịch vụ Quản lý chuyến đi & Rider (Port 5001)
│   │       ├── MatchingPricing/                        # Dịch vụ Ghép tài xế & Định giá cước (Port 5002)
│   │       └── Payment/                                # Dịch vụ Thanh toán, Hoàn tiền, Sổ cái (Port 5003)
│   ├── tests/                                          # 9 dự án Unit & Integration tests (241 test cases)
│   ├── RideLite_Backend.postman_collection.json        # Postman collection HỢP NHẤT toàn bộ backend (Gateway, Trip, Matching, Payment)
│   ├── Trip_Service.postman_collection.json            # Postman collection test API Trip
│   ├── Matching_Pricing_Service.postman_collection.json# Postman collection test API Matching & Pricing
│   └── Payment_Service.postman_collection.json         # Postman collection test API Payment
├── docs/                                               # Tài liệu kỹ thuật dự án
└── README.md                                           # Giới thiệu tổng quan
```

### Danh mục dịch vụ và cổng mạng mặc định:

| Dịch vụ | Cổng HTTP | Database PostgreSQL | Health Check Endpoint |
| :--- | :--- | :--- | :--- |
| **ApiGateway** | `5000` | _Không có_ | `GET http://localhost:5000/api/health` |
| **Trip Service** | `5001` | `ridelite_trip` | `GET http://localhost:5001/health` |
| **MatchingPricing Service** | `5002` | `ridelite_matching_pricing` | `GET http://localhost:5002/health` |
| **Payment Service** | `5003` | `ridelite_payment` | `GET http://localhost:5003/health` |

---

## 2. Yêu cầu hệ thống và công cụ cần chuẩn bị

| Công cụ | Phiên bản yêu cầu | Mục đích |
| :--- | :--- | :--- |
| **.NET SDK** | **10.0.401** trở lên (nhánh `.NET 10.0`) | Biên dịch, chạy ứng dụng và test |
| **PostgreSQL** | **15.x / 16.x** cài đặt trực tiếp trên máy | Lưu trữ cơ sở dữ liệu cho 3 microservices |
| **Git** | Bản mới nhất | Quản lý mã nguồn |
| **Terminal Bash** | Git Bash trên Windows; Bash trên Linux/macOS | Thực thi các dòng lệnh |
| **Postman / cURL** | Bản mới nhất | Kiểm thử các API nghiệp vụ |

> [!IMPORTANT]
> Tệp `backend/global.json` quy định `rollForward: latestFeature` cho `version: 10.0.401`. Chắc chắn rằng máy bạn đã cài đặt .NET 10 SDK tương thích. Kiểm tra bằng lệnh: `dotnet --version`.

---

## 3. Khởi chạy toàn bộ hệ thống bằng Docker Compose (Khuyên dùng)

Cách nhanh nhất để chạy toàn bộ hệ thống (PostgreSQL PostGIS, Mailpit SMTP, 3 Microservices và API Gateway) mà không cần cài đặt .NET SDK hay PostgreSQL trên máy host là sử dụng Docker Compose.

### Bước 1: Chuẩn bị tệp cấu hình môi trường
Tại thư mục gốc `ride-lite/`:
```bash
python3 scripts/sync-env.py
```
Điền `POSTGRES_PASSWORD`, `TRIP_DB_PASSWORD`, `MATCHING_DB_PASSWORD` và `PAYMENT_DB_PASSWORD` trong `.env`. Mỗi tài khoản dùng một mật khẩu riêng. Cổng PostgreSQL ánh xạ từ Compose chỉ lắng nghe trên `127.0.0.1`.

Chạy lại `python3 scripts/sync-env.py` khi mẫu có thêm biến. Script bổ sung khóa thiếu từ `.env.example` và giữ nguyên các giá trị, nhận xét cùng khóa riêng đang có trong `.env`.

Điền mật khẩu quản trị Keycloak và ba client secret trong `.env` trước lần khởi động đầu tiên. [Cấu hình JWT cho API Gateway](#cấu-hình-jwt-cho-api-gateway)

### Bước 2: Khởi chạy toàn bộ container
```bash
docker compose up -d --build
```

Lệnh trên sẽ tự động:
1. Tải image cơ sở và build đa tầng (multi-stage) cho cả 4 dịch vụ (`ApiGateway`, `Trip`, `MatchingPricing`, `Payment`).
2. Khởi tạo container PostgreSQL với extension PostGIS.
3. Tự động tạo 3 cơ sở dữ liệu độc lập (`ridelite_trip`, `ridelite_matching_pricing`, `ridelite_payment`) và nạp toàn bộ cấu trúc bảng thông qua kịch bản `docker/init-db/`.
4. Khởi chạy Mailpit (SMTP server tại cổng `1025`, Web UI trực quan tại cổng `8025`).
5. Kết nối toàn bộ dịch vụ qua mạng ảo nội bộ `ridelite-network`.

### Bước 3: Kiểm tra trạng thái và logs
```bash
# Xem trạng thái các container đang chạy
docker compose ps

# Xem logs của toàn bộ hệ thống
docker compose logs -f

# Hoặc xem logs của một dịch vụ cụ thể
docker compose logs -f trip-service
docker compose logs -f matching-pricing-service
docker compose logs -f payment-service
docker compose logs -f api-gateway
```

### Bước 4: Dừng hệ thống
```bash
# Dừng các container (dữ liệu cơ sở dữ liệu vẫn được lưu trong volume)
docker compose down

# Dừng và xóa toàn bộ volume dữ liệu database
docker compose down -v
```

---

### Nâng cấp volume PostgreSQL

Điền ba mật khẩu runtime mới trong `.env` và dùng mật khẩu quản trị đang có hiệu lực trên volume để khởi động PostgreSQL. Với volume từng dùng mật khẩu quản trị mặc định cũ, đăng nhập bằng tài khoản quản trị, đổi mật khẩu bằng lệnh `\password` trong `psql`, cập nhật `.env` rồi tạo lại container PostgreSQL. Dừng các service trong lúc áp dụng migration và cấp quyền.

```bash
docker compose stop trip-service matching-pricing-service payment-service
docker compose up -d --wait postgres
# Áp dụng migration tương ứng với phiên bản đang triển khai nếu schema còn thiếu.
docker compose exec -T postgres bash /opt/ridelite/postgres/configure-roles.sh
docker compose up -d --build
```

Khi đổi mật khẩu runtime, cập nhật biến tương ứng trong `.env`, chạy lại `docker compose up -d --wait postgres` và script cấp quyền, rồi tạo lại container service dùng mật khẩu mới.

## 4. Cài đặt và cấu hình Cơ sở dữ liệu thủ công (PostgreSQL Local)

Hệ thống sử dụng PostgreSQL chạy ở cổng mặc định `5432`. Mỗi microservice sử dụng một cơ sở dữ liệu độc lập.

### Bước 1: Khởi động dịch vụ PostgreSQL trên máy
Đảm bảo PostgreSQL service đang chạy:
- **Linux**:
  ```bash
  sudo systemctl start postgresql
  sudo systemctl status postgresql
  ```
- **macOS**:
  ```bash
  brew services start postgresql
  ```
- **Windows**: Mở `services.msc` và đảm bảo service `postgresql-x64-...` đang ở trạng thái `Running`.

### Bước 2: Tạo 3 cơ sở dữ liệu
Bạn có thể dùng công cụ dòng lệnh `psql` hoặc các công cụ giao diện như **pgAdmin / DBeaver / Navicat**.

#### Cách A: Dùng giao diện psql CLI
Đăng nhập vào psql bằng user `postgres`:
```bash
# Trên Linux/macOS
sudo -u postgres psql

# Hoặc qua kết nối localhost
psql -U postgres -h localhost
```

Chạy 3 câu lệnh SQL sau để tạo cơ sở dữ liệu:
```sql
CREATE DATABASE ridelite_trip;
CREATE DATABASE ridelite_matching_pricing;
CREATE DATABASE ridelite_payment;
\q
```

#### Cách B: Chạy lệnh trực tiếp từ terminal
```bash
psql -U postgres -h localhost -c "CREATE DATABASE ridelite_trip;"
psql -U postgres -h localhost -c "CREATE DATABASE ridelite_matching_pricing;"
psql -U postgres -h localhost -c "CREATE DATABASE ridelite_payment;"
```

### Cấu hình tài khoản database

| Service | Database | Tài khoản runtime | Biến cấp mật khẩu |
| --- | --- | --- | --- |
| Trip | `ridelite_trip` | `ridelite_trip_app` | `TRIP_DB_PASSWORD` |
| MatchingPricing | `ridelite_matching_pricing` | `ridelite_matching_pricing_app` | `MATCHING_DB_PASSWORD` |
| Payment | `ridelite_payment` | `ridelite_payment_app` | `PAYMENT_DB_PASSWORD` |

Tài khoản quản trị chịu trách nhiệm tạo database và áp dụng migration. Sau migration, đặt các biến mật khẩu runtime, thông số `PGHOST`/`PGPORT` và thông tin đăng nhập quản trị. Từ thư mục gốc repo, chạy `bash docker/postgres/configure-roles.sh` để cấp quyền truy cập, thao tác bảng nghiệp vụ và dùng sequence. Các quyền mặc định áp dụng cho bảng và sequence do cùng tài khoản quản trị tạo sau này.

Với PostgreSQL ngoài Compose, thêm nhóm dòng `local` và `host` dành riêng cho các role `ridelite_*_app` vào đầu `pg_hba.conf`. Sau đó dùng `SELECT pg_reload_conf();` để nạp lại. Ba tài khoản runtime chỉ được kết nối vào database tương ứng. [Mẫu quy tắc PostgreSQL](../docker/postgres/pg_hba.conf) · [Cách PostgreSQL chọn quy tắc xác thực](https://www.postgresql.org/docs/17/auth-pg-hba-conf.html)

Khi chạy trực tiếp service .NET, đặt `ConnectionStrings__Database` theo database và tài khoản runtime, rồi cấp mật khẩu qua `PGPASSWORD`. [Lệnh khởi động từng service](../README.md#6-khởi-chạy-thủ-công-từng-dịch-vụ-terminal-riêng-lẻ) · [Cấu hình kết nối Npgsql](https://www.npgsql.org/doc/connection-string-parameters.html)

---

## 4. Các bước cài đặt mã nguồn Backend

Mở terminal Bash (Git Bash trên Windows hoặc Bash trên Linux/macOS) tại thư mục `ride-lite`:

### Bước 1: Di chuyển vào thư mục backend và kiểm tra môi trường
```bash
cd backend
dotnet --version
dotnet --list-sdks
```

### Bước 2: Khôi phục công cụ cục bộ (Local Tools)
Dự án quản lý công cụ `dotnet-ef` (Entity Framework Core CLI v10.0.14) qua manifest:
```bash
dotnet tool restore
dotnet ef --version
```

### Bước 3: Tải các gói thư viện phụ thuộc (Restore)
```bash
dotnet restore RideLite.slnx
```

### Bước 4: Áp dụng Migration vào Cơ sở dữ liệu
Trước mỗi lệnh, dùng `ConnectionStrings__Database` trỏ vào database tương ứng với tài khoản quản trị và nạp mật khẩu vào `PGPASSWORD`. Chạy từ thư mục `backend/`. [Ví dụ lệnh migration theo từng database](../README.md#bước-3-áp-dụng-migration-vào-cơ-sở-dữ-liệu)

1. **Trip Service Migration**:
   ```bash
   dotnet ef database update \
     --project src/Services/Trip/Trip.Infrastructure/Trip.Infrastructure.csproj \
     --startup-project src/Services/Trip/Trip.Presentation/Trip.Presentation.csproj
   ```

2. **Matching & Pricing Service Migration**:
   ```bash
   dotnet ef database update \
     --project src/Services/MatchingPricing/MatchingPricing.Infrastructure/MatchingPricing.Infrastructure.csproj \
     --startup-project src/Services/MatchingPricing/MatchingPricing.Presentation/MatchingPricing.Presentation.csproj
   ```

3. **Payment Service Migration**:
   ```bash
   dotnet ef database update \
     --project src/Services/Payment/Payment.Infrastructure/Payment.Infrastructure.csproj \
     --startup-project src/Services/Payment/Payment.Presentation/Payment.Presentation.csproj
   ```

Với database đã có dữ liệu, migration `ReleaseDroppedOffDrivers` của Trip xếp lịch trả tài xế cho các chuyến đã trả khách còn chờ thanh toán. Migration `UniqueSettlementReceipt` của Payment ngăn một mã chứng từ hoàn online được ghi cho hai hồ sơ. Migration `AddSePayV2Checkout` lưu tài khoản và VA cho đơn chuyển khoản mới. Áp dụng thêm `LinkTripCompensation` cho Payment và `RecordCompensationFailure` cho Trip để hai dịch vụ đối chiếu số tiền đã hoàn và lưu lúc bồi thường thất bại. Với hồ sơ cũ đang chờ do lỗi, operator gửi lại `POST /api/trips/{id}/compensation` để xử lý lại cùng hồ sơ. Volume mới nhận các thay đổi từ script khởi tạo.

*Kết quả mong đợi:* Dòng thông báo `Applying migration '...'` và `Done.` hiển thị cho từng dịch vụ mà không có lỗi.

### Bước 5: Biên dịch toàn bộ Solution
```bash
dotnet build RideLite.slnx --no-restore
```
*Kết quả mong đợi:* `Build succeeded.` với `0 Error(s)`.

---

## 5. Khởi chạy các ứng dụng

Để chạy toàn bộ hệ sinh thái, mở **4 cửa sổ terminal riêng biệt**, tất cả đều tại thư mục `ride-lite/backend/`:

### Terminal 1: Khởi chạy Trip Service (Port 5001)
```bash
dotnet run --project src/Services/Trip/Trip.Presentation/Trip.Presentation.csproj --launch-profile http
```
- Endpoint: `http://localhost:5001`
- Kiểm tra trạng thái: `http://localhost:5001/health`

### Terminal 2: Khởi chạy Matching & Pricing Service (Port 5002)
```bash
dotnet run --project src/Services/MatchingPricing/MatchingPricing.Presentation/MatchingPricing.Presentation.csproj --launch-profile http
```
- Endpoint: `http://localhost:5002`
- Kiểm tra trạng thái: `http://localhost:5002/health`

### Terminal 3: Khởi chạy Payment Service (Port 5003)
```bash
dotnet run --project src/Services/Payment/Payment.Presentation/Payment.Presentation.csproj --launch-profile http
```
- Endpoint: `http://localhost:5003`
- Kiểm tra trạng thái: `http://localhost:5003/health`

### Terminal 4: Khởi chạy ApiGateway (Port 5000)
```bash
dotnet run --project src/Gateway/ApiGateway/ApiGateway.csproj --launch-profile http
```
- Endpoint: `http://localhost:5000`
- Kiểm tra trạng thái tại `http://localhost:5000/api/health`.

> [!TIP]
> Nhấn `Ctrl+C` tại từng cửa sổ terminal bất kỳ lúc nào để dừng dịch vụ đó.

### Cấu hình JWT cho API Gateway

Docker Compose local chạy Keycloak tại `http://localhost:8085`, dùng realm `ridelite` trong [ridelite-realm.json](../docker/keycloak/ridelite-realm.json). Keycloak đăng nhập người dùng, phát JWT, ký RS256 và đặt thời hạn access token là 15 phút. Gateway và từng service lấy khóa công khai qua OIDC discovery, kiểm tra chữ ký, issuer, audience, `sub` và thời hạn.

1. Điền `KEYCLOAK_ADMIN_PASSWORD`, `JWT_TRIP_CLIENT_SECRET`, `JWT_MATCHING_CLIENT_SECRET` và `JWT_PAYMENT_CLIENT_SECRET` trong `.env`. Tạo từng giá trị riêng bằng `openssl rand -hex 32`. Realm import dùng các giá trị này để cấp thông tin xác thực cho ba service. Khi xoay secret sau lần khởi tạo đầu tiên, cập nhật client tương ứng trong Keycloak và giá trị trong `.env`.
2. Chạy `docker compose up -d --build`. Vào Keycloak Admin Console, chuyển sang realm `ridelite`, tạo tài khoản đầu tiên và gán realm role `operator`. Đặt mật khẩu trong tab **Credentials**.
3. Dùng access token của `operator` gọi `POST /api/riders` hoặc `POST /api/drivers` để tạo hồ sơ. Với tài khoản khách hoặc tài xế, gán realm role `rider` hoặc `driver` và lưu ID từ API vào thuộc tính `rider_id` hoặc `driver_id` của tài khoản Keycloak. Chỉ quản trị viên Keycloak được sửa hai thuộc tính này.

Trong Postman, chọn **OAuth 2.0** và **Authorization Code (With PKCE)** với thông số sau. Lấy **access token** sau khi đăng nhập rồi lưu vào biến `accessToken` của collection.

| Trường | Giá trị local |
| --- | --- |
| Client ID | `ridelite-client` |
| Auth URL | `http://localhost:8085/realms/ridelite/protocol/openid-connect/auth` |
| Access Token URL | `http://localhost:8085/realms/ridelite/protocol/openid-connect/token` |
| Callback URL | `https://oauth.pstmn.io/v1/browser-callback` khi chọn **Authorize using browser** |
| Scope | `openid` |
| Code Challenge Method | `SHA-256` |

Gọi `GET /api/auth/me` qua Gateway để xem `issuer`, `subject`, vai trò và ID hồ sơ. Thiếu token, JWT sai chữ ký hoặc hết hạn trả `401`. Token hợp lệ nhưng sai vai trò hoặc không sở hữu tài nguyên trả `403`.

| Vai trò | Quyền chính |
| --- | --- |
| `rider` | Đọc và sửa hồ sơ của mình, tạo và xác nhận chuyến của mình, tra cứu hoặc tiếp tục thanh toán chuyến của mình. |
| `driver` | Đọc hồ sơ, cập nhật vị trí và trạng thái của mình. Nhận hoặc từ chối đề xuất được gửi cho mình, cập nhật tiến trình chuyến được giao và đọc thanh toán liên quan. |
| `operator` | Tạo và quản lý hồ sơ Rider hoặc Driver, vận hành chuyến, xác nhận tiền mặt, quản lý hoàn tiền và sổ cái. |
| Tài khoản service | Dùng OAuth 2.0 Client Credentials. Trip lấy giá, điều phối và tạo giao dịch. MatchingPricing cập nhật gán tài xế. Payment cập nhật kết quả thanh toán. |

Health check, `/api/payments/checkout-return` và các callback SePay nhận request không kèm Bearer của RideLite. Payment xác thực IPN Cổng thanh toán bằng `X-Secret-Key` và webhook chuyển khoản v2 bằng HMAC-SHA256. [Cấu hình các biến SePay và chạy thử](../README.md#7-thanh-toán-tiền-mặt-và-sepay-sandbox)

Khi chạy .NET trực tiếp với Keycloak local, đặt `Jwt__Authority=http://localhost:8085/realms/ridelite`, `Jwt__Audience=ridelite-api` và `Jwt__AllowHttpMetadata=true` ở môi trường `Development`. Với mỗi service, đặt `ServiceIdentity__TokenEndpoint` bằng URL access token trong bảng, `ServiceIdentity__ClientId` bằng `trip-service`, `matching-pricing-service` hoặc `payment-service` và `ServiceIdentity__ClientSecret` tương ứng.

Khi triển khai với nhà cung cấp OIDC qua HTTPS, đặt `RIDELITE_ENVIRONMENT=Production`, `JWT_AUTHORITY`, `JWT_AUDIENCE`, `JWT_TOKEN_ENDPOINT` và ba client secret trong `.env`. Nếu dùng URL discovery mặc định của issuer, đặt `JWT_METADATA_ADDRESS=`. Cấu hình nhà cung cấp cấp access token riêng cho audience API, phát claim `role` và thuộc tính định danh được quản trị. Chỉ khởi chạy các service ứng dụng và hạ tầng cần thiết khi sử dụng OIDC bên ngoài.

---

## 6. Kiểm tra và xác nhận hệ thống hoạt động

### 6.1. Kiểm tra sức khỏe các dịch vụ (Health Check)
Mở một terminal khác và dùng lệnh `curl` (hoặc mở trực tiếp trên trình duyệt):

```bash
# Gateway
curl -i http://localhost:5000/api/health
# Kết quả: 200 OK - {"status":"apigateway active"}

# Trip Service
curl -i http://localhost:5001/health
# Kết quả: {"status":"trip-service active"}

# Matching & Pricing Service
curl -i http://localhost:5002/health
# Kết quả: {"status":"matchingpricing-service active"}

# Payment Service
curl -i http://localhost:5003/health
# Kết quả: {"status":"payment-service active"}
```

### 6.2. Kiểm tra OpenAPI Specification (JSON)
Khi chạy ở môi trường `Development`, từng microservice cung cấp tài liệu OpenAPI tại:
- Trip Service: <http://localhost:5001/openapi/v1.json>
- Matching & Pricing Service: <http://localhost:5002/openapi/v1.json>
- Payment Service: <http://localhost:5003/openapi/v1.json>

Gọi `GET /api/payment-methods` ở cổng Gateway `5000` kèm Bearer. Sau khi xác thực, Gateway bỏ prefix `/api` và chuyển thành `GET /payment-methods` tới Payment Service ở cổng `5003`. [Bảng route của Gateway](API-PRESERVE-PATH.md)

### 6.3. Kiểm thử API bằng Postman Collection
Dự án đã đính kèm sẵn các bộ sưu tập Postman hoàn chỉnh ngay trong thư mục `backend/`:

1. **`RideLite_Backend.postman_collection.json` (Khuyên dùng)**:
   - Bộ sưu tập **HỢP NHẤT** toàn bộ 4 dịch vụ với biến `baseUrl` mặc định trỏ vào API Gateway (`http://localhost:5000`).
   - Phân chia thành 4 thư mục rõ ràng:
     - `00. API Gateway & Health Checks`: Kiểm tra Gateway và định tuyến health của 3 microservice.
     - `01. Trip Service`: Quản lý Rider và chu trình trạng thái chuyến đi.
     - `02. Matching & Pricing Service`: Quản lý Driver, GPS PostGIS, Gán cuốc và Chiến lược định giá.
     - `03. Payment Service`: Cổng thanh toán, phương thức, thanh toán, hoàn tiền và sổ cái kế toán.
2. **Các collection riêng lẻ**:
   - `Trip_Service.postman_collection.json`: Kiểm thử riêng biệt Trip Service (`http://localhost:5001`).
   - `Matching_Pricing_Service.postman_collection.json`: Kiểm thử riêng biệt Matching & Pricing Service (`http://localhost:5002`).
   - `Payment_Service.postman_collection.json`: Kiểm thử riêng biệt Payment Service (`http://localhost:5003`).

**Cách sử dụng:**
1. Mở Postman -> Chọn **Import** -> Kéo thả tệp `RideLite_Backend.postman_collection.json` (hoặc các collection riêng lẻ) vào Postman.
2. Với collection hợp nhất, `baseUrl` mặc định là `http://localhost:5000` (API Gateway). Điền access token vào biến `accessToken` trong Postman.
3. Tiến hành gọi thử các request theo thứ tự, các biến (`riderId`, `tripId`, `driverId`, `paymentId`...) sẽ được script tự động lưu lại để dùng cho các request tiếp theo.

---

## 7. Chạy kiểm thử tự động (Testing)

Dự án sở hữu **499 bài kiểm thử tự động** bao gồm cả Unit Tests (Domain, Application) và Integration Tests (Controllers, Repositories). Các bài kiểm thử tích hợp sử dụng cơ chế SQLite In-Memory, do đó **không phụ thuộc vào PostgreSQL**.

Từ thư mục `backend/`, chạy:

```bash
dotnet test RideLite.slnx
```

Kết quả mong đợi:
```text
Test run summary: Passed!
  total: 241
  failed: 0
  succeeded: 241
  skipped: 0
```

---

## 8. Cấu hình trên máy cá nhân & Đổi cổng khi bị trùng

### Đổi cổng HTTP khi bị xung đột
Nếu một trong các cổng `5000`, `5001`, `5002`, `5003` bị chiếm dụng bởi ứng dụng khác trên máy bạn:
- Tạm thời chỉ định cổng mới khi chạy:
  ```bash
  dotnet run --project src/Services/Trip/Trip.Presentation/Trip.Presentation.csproj --launch-profile http -- --urls http://localhost:5101
  ```
- Hoặc chỉnh sửa trực tiếp trong file `Properties/launchSettings.json` của dịch vụ tương ứng.
- **Lưu ý:** Nếu đổi cổng dịch vụ, cần cập nhật lại địa chỉ đích tương ứng trong `src/Gateway/ApiGateway/appsettings.json` và biến `baseUrl` trong Postman collection.

---

## 9. Các lỗi thường gặp và cách xử lý (Troubleshooting)

| Hiện tượng lỗi | Nguyên nhân | Cách khắc phục |
| :--- | :--- | :--- |
| **`Cannot connect to 127.0.0.1:5432` / `Connection refused`** | PostgreSQL service chưa được bật. | Khởi động PostgreSQL service bằng `sudo systemctl start postgresql` (Linux) hoặc qua `Services` (Windows). |
| **`password authentication failed`** | Xác thực PostgreSQL thất bại. | Kiểm tra tài khoản và `PGPASSWORD` của service. Với volume đã có, xác nhận đã chạy script cấp quyền và tạo lại container với secret mới. |
| **`database "ridelite_trip" does not exist`** | Chưa tạo database trước khi chạy migration hoặc chạy app. | Chạy lệnh `CREATE DATABASE ridelite_trip;` (tương tự với `ridelite_matching_pricing` và `ridelite_payment`) qua psql hoặc pgAdmin. |
| **`Cannot find SDK 10.0.401`** | Máy chưa cài .NET 10 SDK hoặc phiên bản cũ hơn 10.0.401. | Tải và cài đặt .NET SDK 10 mới nhất từ trang chủ Microsoft (.NET 10). |
| **`Address already in use`** | Cổng mạng (`5000` - `5003`) đang bị chiếm bởi tiến trình khác. | Tìm và tắt tiến trình đang chạy (dùng `lsof -i :<port>` hoặc `netstat`), hoặc dùng tham số `--urls` để đổi cổng. |
| **`dotnet ef: command not found`** | Chưa khôi phục công cụ CLI cục bộ. | Chạy lệnh `dotnet tool restore` tại thư mục `backend/`. |

---

## 10. Checklist kiểm tra nhanh

- [ ] Đã cài đặt .NET 10 SDK (`dotnet --version` hiển thị 10.0.401+).
- [ ] Dịch vụ PostgreSQL đang chạy ở cổng 5432.
- [ ] Đã tạo đủ 3 database (`ridelite_trip`, `ridelite_matching_pricing`, `ridelite_payment`).
- [ ] Đã chạy `dotnet tool restore` thành công.
- [ ] Đã chạy `dotnet ef database update` cho cả 3 microservice.
- [ ] `dotnet build RideLite.slnx` thành công (`0 Error(s)`).
- [ ] `dotnet test RideLite.slnx` vượt qua 241/241 bài kiểm thử.
- [ ] Khởi động thành công 4 terminal (Gateway: 5000, Trip: 5001, MatchingPricing: 5002, Payment: 5003).
- [ ] Gọi thử `health` endpoint của cả 4 ứng dụng trả về HTTP 200 OK.
