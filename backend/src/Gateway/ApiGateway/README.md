# RideLite API Gateway

API Gateway dùng ASP.NET Core .NET 10 và YARP để định tuyến request đến Trip, MatchingPricing và Payment. Keycloak đăng nhập người dùng, phát access token JWT, ký bằng RS256 và đặt thời hạn 15 phút trong realm local. Gateway lấy khóa công khai qua OIDC discovery để kiểm tra chữ ký, issuer, audience, `sub` và thời hạn token trước khi chuyển request. Mỗi service kiểm tra lại JWT và quyền trên dữ liệu nghiệp vụ.

## 1. Chạy bằng Docker Compose

Chạy các lệnh từ thư mục gốc `ride-lite`.

```bash
# Tạo .env nếu đây là lần chạy đầu
test -f .env || cp .env.example .env
```

Khi tạo `.env` lần đầu, đặt giá trị mới cho `KEYCLOAK_ADMIN_PASSWORD`, `JWT_TRIP_CLIENT_SECRET`, `JWT_MATCHING_CLIENT_SECRET` và `JWT_PAYMENT_CLIENT_SECRET`. Chạy `openssl rand -hex 32` riêng cho từng biến. Nếu đã có `.env` đang dùng, giữ các giá trị đã cấu hình. Khi đổi client secret sau khi Keycloak đã import realm, cập nhật cả client tương ứng trong Keycloak và `.env`.

```bash
docker compose up -d --build
docker compose ps
curl -i http://localhost:5000/api/health
```

Gateway mặc định ở `http://localhost:5000` và Keycloak ở `http://localhost:8085`. Nếu đổi `GATEWAY_PORT` hoặc `KEYCLOAK_PORT`, sửa URL tương ứng trong các ví dụ và biến `baseUrl` trong Postman.

| Biến Compose | Giá trị mặc định local | Mục đích |
| --- | --- | --- |
| `GATEWAY_BIND_ADDRESS` | `127.0.0.1` | Địa chỉ bind của Gateway trên máy host |
| `GATEWAY_PORT` | `5000` | Cổng Gateway trên máy host |
| `KEYCLOAK_PORT` | `8085` | Cổng Keycloak trên máy host |
| `JWT_AUTHORITY` | `http://localhost:8085/realms/ridelite` | Issuer phải khớp claim `iss` |
| `JWT_AUDIENCE` | `ridelite-api` | Audience phải có trong claim `aud` |
| `JWT_METADATA_ADDRESS` | `http://identity:8080/realms/ridelite/.well-known/openid-configuration` | Địa chỉ discovery mà container dùng để lấy cấu hình OIDC và tìm khóa công khai |
| `JWT_ALLOW_HTTP_METADATA` | `true` | Cho phép HTTP trong môi trường `Development` |

Khi chỉ chạy Gateway bằng .NET trên máy host, khởi động Keycloak và ba service trước, rồi chạy lệnh sau. Cổng Gateway `5000` cần còn trống. Thay cổng Keycloak nếu đã đổi `KEYCLOAK_PORT`.

```bash
Jwt__Authority=http://localhost:8085/realms/ridelite \
Jwt__Audience=ridelite-api \
Jwt__AllowHttpMetadata=true \
dotnet run --project backend/src/Gateway/ApiGateway --launch-profile http
```

## 2. Lấy access token và thử trên Postman

1. Mở Keycloak Admin Console tại `http://localhost:8085/admin/`, đăng nhập bằng thông tin quản trị trong `.env` và chuyển sang realm `ridelite`.
2. Nếu chưa có tài khoản vận hành, tạo user trong **Users**, đặt mật khẩu trong **Credentials** và gán realm role `operator` trong **Role mapping**.
3. Trong Postman, chọn **OAuth 2.0**, **Authorization Code (With PKCE)** và **Authorize using browser**, rồi nhập các thông số dưới đây.
4. Chọn **Get New Access Token**, đăng nhập bằng tài khoản `operator` vừa tạo và lưu access token vào biến `accessToken` của collection RideLite. Chạy request **Danh tính tài khoản hiện tại** để xem `issuer`, `subject`, `roles`, `riderId` và `driverId`. [Postman collection](../../../../postman/RideLite_Backend.postman_collection.json)

| Trường | Giá trị local |
| --- | --- |
| Client ID | `ridelite-client` |
| Auth URL | `http://localhost:8085/realms/ridelite/protocol/openid-connect/auth` |
| Access Token URL | `http://localhost:8085/realms/ridelite/protocol/openid-connect/token` |
| Callback URL | `https://oauth.pstmn.io/v1/browser-callback` |
| Code Challenge Method | `SHA-256` |
| Scope | `openid` |

Nếu đã có access token, có thể thử bằng curl. Đặt token vào biến shell `ACCESS_TOKEN` trước khi chạy lệnh thứ hai.

```bash
curl -i http://localhost:5000/api/auth/me
curl -i -H "Authorization: Bearer $ACCESS_TOKEN" http://localhost:5000/api/auth/me
```

Lệnh đầu trả `401`. Lệnh sau trả `200` với token hợp lệ có vai trò RideLite. ID hồ sơ có thể là `null` với tài khoản `operator`. Để thử bằng tài khoản `rider` hoặc `driver`, tạo hồ sơ qua Gateway bằng token `operator`, sau đó gán role và thuộc tính `rider_id` hoặc `driver_id` tương ứng trong Keycloak. Lấy token mới sau khi cập nhật quyền hoặc thuộc tính tài khoản.

## 3. Định tuyến và phân quyền

YARP bỏ tiền tố `/api` khi chuyển tiếp. Ví dụ, `GET /api/trips/123` qua Gateway thành `GET /trips/123` tại Trip. Gateway đặt `X-RideLite-PathBase: /api` để service tạo liên kết theo đường dẫn phía client.

| Tuyến qua Gateway | Nơi xử lý | Quyền truy cập |
| --- | --- | --- |
| `GET /api/health` | Gateway | Công khai |
| `GET /api/health/trips`, `/api/health/drivers`, `/api/health/payments` | Service tương ứng | Công khai |
| `GET /api/auth/me` | Gateway | `rider`, `driver` hoặc `operator` |
| `GET /api/trips/{id}/overview` | Gateway | Rider của chuyến, tài xế được phân công hoặc `operator` |
| `/api/trips`, `/api/trip-quotes`, `/api/riders` | Trip | Theo vai trò và quyền trên hồ sơ hoặc chuyến |
| `/api/drivers`, `/api/assignments`, `/api/price-calculations`, `/api/price-estimates` | MatchingPricing | Theo vai trò và quyền trên hồ sơ hoặc đề xuất |
| `/api/payments`, `/api/payment-methods` | Payment | Theo vai trò và quyền trên chuyến liên quan |
| `POST /api/payments/{id}/confirm-cash`, `/api/refunds`, `/api/payment-ledger-entries`, `/api/refund-ledger-entries` | Payment | `operator` |
| `GET /api/payments/checkout-return` | Payment | Công khai để trình duyệt quay về từ SePay |
| `POST /api/payment-notifications/sepay` | Payment | Payment kiểm tra `X-Secret-Key` |

`POST /api/trips/{id}/mark-paid` trả `404` tại Gateway. Payment gọi endpoint tương ứng của Trip bằng token service cấp qua OAuth 2.0 Client Credentials. Tương tự, Trip và MatchingPricing dùng token service riêng cho các cuộc gọi nội bộ.

### Chi tiết chuyến tổng hợp

```bash
curl -i -H "Authorization: Bearer $ACCESS_TOKEN" http://localhost:5000/api/trips/123/overview
```

| Trường | Nội dung |
| --- | --- |
| `trip` | Chi tiết từ Trip, cùng cấu trúc với `GET /api/trips/{id}`. |
| `driver` | `id` và `fullName` từ MatchingPricing. Giá trị là `null` khi chuyến chưa có tài xế. |
| `payment` | `id`, `tripId`, `paymentMethod`, `amount`, `status` và `paidAt` từ Payment. Gateway ưu tiên `paymentId` trên chuyến và tra theo mã chuyến khi mã thanh toán chưa được cập nhật. Giá trị là `null` khi chưa có giao dịch. |

Gateway đọc Trip trước để kiểm tra quyền, sau đó gọi MatchingPricing và Payment song song khi chuyến đã có tài xế. Token thiếu hoặc không hợp lệ trả `401`, không có quyền trên chuyến trả `403`, và chuyến không tồn tại trả `404`. Lỗi khi đọc dịch vụ trả `502`. Nếu quá thời hạn tổng cộng 5 giây, Gateway trả `504`.

### Lời mời dành cho tài xế

`GET /api/assignments/me` dùng vai trò `driver` và `driver_id` trong access token. API trả các lời mời `OFFERED` chưa tới `expiresAt`, mới nhất trước, hoặc `[]` nếu chưa có lời mời còn hạn.

```bash
curl -H "Authorization: Bearer $ACCESS_TOKEN" http://localhost:5000/api/assignments/me
curl -X POST -H "Authorization: Bearer $ACCESS_TOKEN" \
  "http://localhost:5000/api/assignments/$ASSIGNMENT_ID/accept"
```

Đặt `ASSIGNMENT_ID` bằng trường `id` của lời mời. Dùng `/reject` để từ chối. Cả hai thao tác dùng cùng access token và cho phép tài xế gửi request với body rỗng. Operator tiếp tục gửi `driverId` trong JSON khi thao tác thay tài xế.

## 4. Giới hạn tần suất

| Chính sách YARP | Phạm vi | Mặc định |
| --- | --- | --- |
| `Api` | Mỗi `sub` của JWT hợp lệ trên từng tuyến YARP, `GET /api/auth/me` và `GET /api/trips/{id}/overview`. Request thiếu JWT hợp lệ dùng hạn mức theo IP kết nối trên cùng tuyến. | 120 request trong 60 giây |
| `SePayCheckoutReturn` | Mỗi IP kết nối gọi `GET /api/payments/checkout-return`. | 60 request trong 60 giây |
| `SePayIpn` | Mỗi IP kết nối gọi `POST /api/payment-notifications/sepay`. | 300 request trong 60 giây |

Mỗi hạn mức dùng cửa sổ cố định. Các URL cùng khớp một tuyến YARP dùng chung hạn mức của tuyến đó, ví dụ `/api/trips/123` và `/api/trips/456`. Các tuyến health check được miễn giới hạn. Gateway lấy IP từ kết nối trực tiếp.

Khi hết lượt, Gateway trả `429 Too Many Requests` dạng `application/problem+json` và header `Retry-After` tính bằng giây. Gateway từ chối ngay trước khi chuyển tiếp đến service. Request thiếu JWT hợp lệ trên tuyến yêu cầu đăng nhập trả `401` khi còn lượt.

Chỉnh `PermitLimit` và `WindowSeconds` trong phần `RateLimiting` của [appsettings.json](appsettings.json), hoặc truyền biến môi trường vào tiến trình Gateway, ví dụ `RateLimiting__Api__PermitLimit=90`. Khởi động lại Gateway sau khi đổi hạn mức. Bộ đếm nằm trong bộ nhớ của từng instance Gateway.

## 5. Kiểm tra khi gặp lỗi

| HTTP | Kiểm tra |
| --- | --- |
| `401 Unauthorized` | Header `Authorization: Bearer ...`, loại token đang gửi, thời hạn, issuer, audience và kết nối từ Gateway đến OIDC discovery. |
| `403 Forbidden` | Vai trò và ID hồ sơ trong `GET /api/auth/me`. Với API theo tài nguyên, kiểm tra ID người sở hữu hoặc tài xế được giao chuyến. |
| `404 Not Found` | Tiền tố `/api`, phương thức HTTP, đường dẫn và ID tài nguyên. Kiểm tra route trong `appsettings.json`. |
| `429 Too Many Requests` | Chờ theo header `Retry-After` trước khi gửi lại. Kiểm tra chính sách `RateLimiting` gắn với tuyến. |
| `502 Bad Gateway` | Trạng thái service đích và URL đích của cluster trong Compose hoặc `appsettings.json`. |

```bash
docker compose logs --tail=50 api-gateway identity
```

Mã nguồn Gateway nằm trong [Program.cs](Program.cs), các tuyến YARP trong [appsettings.json](appsettings.json) và xác minh JWT trong [RideLiteAuthentication.cs](../../BuildingBlocks/RideLite.Security/Authentication/RideLiteAuthentication.cs). Xem thêm cấu hình realm và hướng dẫn chạy các service. [Keycloak realm](../../../../docker/keycloak/ridelite-realm.json) · [Hướng dẫn cài đặt RideLite](../../../../docs/HUONG_DAN_CAI_DAT.md)
