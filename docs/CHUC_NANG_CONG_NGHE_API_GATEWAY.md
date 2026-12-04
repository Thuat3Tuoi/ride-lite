# API Gateway — Chức năng và công nghệ

API Gateway là điểm vào HTTP chung của RideLite. Client dùng tiền tố `/api` để truy cập cả ba service. Gateway trực tiếp xử lý xác thực, giới hạn tần suất và API tổng quan chuyến. Dữ liệu chuyến, tài xế và thanh toán do các service tương ứng sở hữu.

## Chức năng

| Chức năng | Hành vi tại Gateway |
|---|---|
| Định tuyến | Chuyển `/api/trips`, `/api/trip-quotes` và `/api/riders` đến Trip. Chuyển `/api/drivers`, `/api/assignments` và các API giá đến MatchingPricing. Chuyển các API thanh toán, hoàn tiền, bút toán và callback đến Payment. |
| Chuyển đổi đường dẫn | Bỏ tiền tố `/api` khi chuyển tiếp và đặt header `X-RideLite-PathBase` để service tạo liên kết phù hợp cho client đi qua Gateway. |
| Xác thực và phân quyền | Kiểm tra JWT trên route người dùng. Một số thao tác như xác nhận tiền mặt hoặc quản lý hoàn tiền yêu cầu Operator. Callback SePay cho phép nhà cung cấp gọi vào, sau đó Payment xác minh callback. Gateway trả 404 cho yêu cầu công khai `POST /api/trips/{id}/mark-paid`. |
| Xem danh tính hiện tại | `GET /api/auth/me` trả thông tin lấy từ token gồm issuer, subject, vai trò và mã Rider hoặc Driver nếu có. |
| Tổng hợp chuyến | `GET /api/trips/{id}/overview` đọc chuyến từ Trip, dùng mã tài xế và thanh toán để tra hai service còn lại, rồi trả một kết quả gồm `trip`, `driver`, `payment`. Gateway chuyển tiếp token của người gọi để các service kiểm tra quyền. |
| Giới hạn tần suất | Giới hạn theo route và người dùng, hoặc theo IP đối với callback. Theo cấu hình mặc định, mỗi cửa sổ 60 giây cho phép 120 request đối với API thường, 60 cho checkout return và 300 cho thông báo SePay. Khi vượt hạn mức, trả HTTP 429. |
| Kiểm tra trạng thái | `GET /api/health` phản ánh trạng thái của chính Gateway. Ba route `/api/health/trips`, `/api/health/drivers` và `/api/health/payments` chuyển đến từng service để kiểm tra riêng. |

[Route và chính sách mặc định](../backend/src/Gateway/ApiGateway/appsettings.json) · [Endpoint trực tiếp tại Gateway](../backend/src/Gateway/ApiGateway/Program.cs)

## Công nghệ và vai trò

| Công nghệ hoặc pattern | Vai trò trong Gateway |
|---|---|
| ASP.NET Core Minimal API và YARP Reverse Proxy | Minimal API cung cấp các endpoint do Gateway xử lý. YARP chọn cluster đích và biến đổi request cho các route chuyển tiếp. |
| JWT Bearer, Keycloak và authorization policy | Xác minh access token và áp chính sách theo vai trò. Các service tiếp tục kiểm tra quyền trên tài nguyên nghiệp vụ. |
| API Composition, HttpClient và Task.WhenAll | API tổng quan đọc Trip trước, sau đó tra tài xế nếu đã được gán và tra thanh toán song song. Toàn bộ thao tác có thời hạn 5 giây. Gateway trả 504 khi hết thời hạn và 502 khi dữ liệu trả về không hợp lệ. |
| ASP.NET Core Rate Limiting | Fixed-window limiter đếm request theo từng cửa sổ thời gian. Phản hồi 429 dùng Problem Details và có thể kèm header `Retry-After`. |
| OpenTelemetry | Theo dõi request từ client và các lời gọi HTTP ra ngoài. Khi bật xuất OTLP, dữ liệu được chuyển đến Collector dùng chung của hệ thống. |

[Xử lý tổng quan chuyến](../backend/src/Gateway/ApiGateway/TripOverviewEndpoint.cs) · [Rate limiter](../backend/src/Gateway/ApiGateway/GatewayRateLimiting.cs) · [Thư viện YARP và phiên bản .NET](../backend/src/Gateway/ApiGateway/ApiGateway.csproj) · [Cấu hình telemetry dùng chung](../backend/src/BuildingBlocks/RideLite.Messaging/RideLiteTelemetry.cs)
